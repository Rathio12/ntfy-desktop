using System.Diagnostics;
using System.Net.NetworkInformation;
using Microsoft.Win32;
using NtfyTray.Core;

namespace NtfyTray;

sealed class TrayApp : ApplicationContext
{
    readonly Settings settings = Store.Load<Settings>("settings.json");
    readonly Feed feed = Store.Load<Feed>("history.json");
    readonly MainForm window;
    readonly Notifier notifier;
    readonly Subscriptions subscriptions;
    readonly Popups popups;
    readonly Icon idleIcon = MakeIcon(unread: false);
    readonly Icon unreadIcon = MakeIcon(unread: true);
    readonly NotifyIcon tray;
    bool paused;
    readonly AlertRouter router = new();
    // Says so on screen when alerts have not been arriving for a while.
    readonly System.Windows.Forms.Timer offline = new() { Interval = 5 * 60 * 1000 };
    bool refusalShown;
    readonly Forwarder forwarder = new(new HttpClient { Timeout = TimeSpan.FromSeconds(15) });
    bool webhookFailureShown;
    SelfUpdate? selfUpdate;

    public TrayApp(bool showWindow, EventWaitHandle showSignal)
    {
        var firstRun = !Store.Exists("settings.json");
        if (firstRun)
        {
            Store.Save("settings.json", settings);
            if (Store.Override is null) Store.StartsAtLogin = true;
        }

        if (settings.Upgrade()) Store.Save("settings.json", settings);

        feed.Adopt(settings.Server);

        window = new MainForm(settings, feed);
        _ = window.Handle; // Creates the UI thread context that everything below posts to.
        var ui = SynchronizationContext.Current!;

        notifier = new Notifier();
        notifier.Clicked += ShowWindow;

        var web = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        web.DefaultRequestHeaders.UserAgent.ParseAdd("ntfy-desktop");
        var pictures = Pictures.Client();
        Task<byte[]?> Picture(NtfyMessage m) =>
            Pictures.Fetch(pictures, m, m.Server is null ? null : settings.LoginFor(m.Server)?.Header());
        var buttons = Buttons.Client(confirmed: false);
        var confirmedButtons = Buttons.Client(confirmed: true);
        async void Run(MessageButton button)
        {
            try
            {
                if (button.Own is { } own)
                {
                    own();
                    return;
                }
                if (!button.IsRequest)
                {
                    Process.Start(new ProcessStartInfo(button.Url) { UseShellExecute = true });
                    return;
                }
                var local = await Buttons.IsLocal(button.Url);
                if (local && MessageBox.Show(
                    $"This message wants to send a {button.Request!.Method ?? "POST"} request to {new Uri(button.Url).Authority}, on your computer or network.\n\nSend it?",
                    "ntfy-desktop", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                {
                    return;
                }
                if (await Buttons.Send(local ? confirmedButtons : buttons, button) is { } error)
                {
                    Notify(AlertRouter.Notice($"\"{button.Label}\" did not work", error + ".", 3));
                }
            }
            catch (Exception e) { Program.Log(e); }
        }
        popups = new Popups(settings, Picture, Run);
        window.Picture = Picture;
        window.ButtonPressed += Run;
        window.SendRequested += () =>
        {
            using var dialog = new SendDialog(settings, web);
            dialog.ShowDialog(window);
        };
        window.ScreenChanged += popups.Move;
        window.TestRequested += priority =>
        {
            var test = Forwarder.TestAlert(priority);
            Notify(test);
            // A test goes to every webhook, whatever priority it is set to.
            webhookFailureShown = false;
            foreach (var hook in settings.Webhooks) Forward(hook, test);
        };
        window.WebhooksRequested += () =>
        {
            using var dialog = new WebhookDialog(settings, forwarder);
            dialog.ShowDialog(window);
        };

        var http = new HttpClient();
        http.DefaultRequestHeaders.UserAgent.ParseAdd("NtfyTray/1.0");
        subscriptions = new Subscriptions(http, feed, settings.Subscriptions);
        subscriptions.Received += OnMessage;
        subscriptions.Failed += Program.Log;
        subscriptions.Opened += OnConnected;
        subscriptions.Connecting += router.NewConnection;
        subscriptions.Refused += (server, topics) =>
        {
            if (refusalShown) return;
            refusalShown = true;
            Notify(AlertRouter.Notice("No alerts from some topics",
                $"{server} refused: {string.Join(", ", topics)}. Check the login under Servers and logins.", 4));
        };
        offline.Tick += (_, _) =>
        {
            offline.Stop(); // Once per outage.
            Notify(AlertRouter.Notice("Alerts are not arriving",
                "No connection to the server for 5 minutes.", 4));
        };

        var menu = new ContextMenuStrip();
        menu.Items.Add("Open", null, (_, _) => ShowWindow());
        var pause = new ToolStripMenuItem("Pause popups") { CheckOnClick = true };
        pause.CheckedChanged += (_, _) => paused = pause.Checked;
        menu.Items.Add(pause);
        menu.Items.Add("Dismiss all popups", null, (_, _) => popups.DismissAll());
        menu.Items.Add("Exit", null, (_, _) => Exit());

        tray = new NotifyIcon { Icon = idleIcon, Text = "ntfy-desktop", ContextMenuStrip = menu, Visible = true };
        tray.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) ShowWindow(); };

        subscriptions.StatusChanged += text =>
        {
            if (text.StartsWith("Connected") || text == "No topics yet") offline.Stop();
            else if (text != "Connecting…") offline.Enabled = true;
            window.SetStatus(text);
            var tip = $"ntfy-desktop: {text}";
            tray.Text = tip[..Math.Min(127, tip.Length)];
        };
        window.TopicsChanged += () =>
        {
            refusalShown = false;
            subscriptions.Restart();
        };
        window.HistoryCleared += SaveHistory;
        window.Activated += (_, _) => tray.Icon = idleIcon;

        // Reconnect at once after sleep or a network change instead of waiting for a timeout.
        SystemEvents.PowerModeChanged += (_, e) =>
        {
            if (e.Mode == PowerModes.Resume) ui.Post(_ => subscriptions.Restart(), null);
        };
        NetworkChange.NetworkAvailabilityChanged += (_, e) =>
        {
            if (e.IsAvailable) ui.Post(_ => subscriptions.Restart(), null);
        };

        SystemEvents.DisplaySettingsChanged += (_, _) => ui.Post(_ =>
        {
            window.RefreshScreens();
            popups.Move();
        }, null);

        ThreadPool.RegisterWaitForSingleObject(
            showSignal, (_, _) => ui.Post(_ => ShowWindow(), null), null, Timeout.Infinite, false);

        // Restarting is held back while an alert is showing or the window is in use.
        selfUpdate = new SelfUpdate(() => settings.AutoUpdate, () => popups.IsEmpty && !window.Visible, Exit);
        // A card with a button, so it is shown by the app even when Windows notifications are chosen.
        selfUpdate.Found += release => popups.Show(Updates.Notice(release,
            SelfUpdate.Installed ? selfUpdate.InstallNow : null, settings.AutoUpdate));
        selfUpdate.Failed += () => popups.Show(AlertRouter.Notice("The update did not install",
            "It is tried again later. You can also download it from GitHub.", 3));

        subscriptions.Restart(); // Connects.
        if (showWindow || firstRun) ShowWindow();
    }

    void OnConnected(string server, long serverTime)
    {
        // Saved at once, so alerts sent while the PC is off are fetched even before the first one arrives.
        SaveHistory();
        var changed = false;
        foreach (var topic in settings.Topics.Where(t => t.Server == server)) changed |= topic.Connected(serverTime);
        if (changed) Store.Save("settings.json", settings);
    }

    void SaveHistory()
    {
        try { Store.Save("history.json", feed); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Program.Log(e); }
    }

    void OnMessage(NtfyMessage message, bool sentWhileAway)
    {
        // The alert comes first: nothing that follows may stand between it and the screen.
        var topic = Topic.Find(settings.Topics, message);
        switch (router.Route(message, sentWhileAway, topic, paused))
        {
            case CatchUpAction.Show:
                Notify(message);
                break;
            case CatchUpAction.Summarize:
                Notify(AlertRouter.Summary());
                break;
        }

        // Popups being paused does not stop the webhooks.
        foreach (var hook in settings.Webhooks)
        {
            if (Webhook.Wants(hook.MinPriority, message, topic)) Forward(hook, message);
        }

        SaveHistory();
        window.RefreshMessages();
        if (!window.ContainsFocus) tray.Icon = unreadIcon;
    }

    async void Forward(WebhookSetting hook, NtfyMessage message)
    {
        if (hook.GetUrl() is not { } url) return;
        var error = await forwarder.Send(url, message);
        if (error is null) return;
        var name = Forwarder.Describe(url, hook.MinPriority);
        Program.Log(new IOException($"Webhook {name}: {error}"));
        if (webhookFailureShown) return; // Once, so a dead webhook does not add a card to every alert.
        webhookFailureShown = true;
        Notify(AlertRouter.Notice("A webhook did not receive an alert", $"{name}. {error}.", 4));
    }

    void Notify(NtfyMessage message)
    {
        if (settings.StickyPopups || message.Priority >= 5) popups.Show(message);
        else notifier.Show(message);
    }

    void ShowWindow()
    {
        window.Show();
        if (window.WindowState == FormWindowState.Minimized) window.WindowState = FormWindowState.Normal;
        window.Activate();
        tray.Icon = idleIcon;
    }

    void Exit()
    {
        subscriptions.Stop();
        tray.Visible = false;
        tray.Dispose();
        ExitThread();
    }

    static Icon MakeIcon(bool unread)
    {
        using var bitmap = Notifier.Draw(32, unread);
        return Icon.FromHandle(bitmap.GetHicon()); // Made once and kept for the life of the process.
    }
}
