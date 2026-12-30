using System.Net.NetworkInformation;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using NtfyTray.Core;

namespace NtfyDesktop.Mac;

/// <summary>Menu bar app: the same listener and alert rules as the Windows app.</summary>
sealed class App : Application
{
    public override void Initialize()
    {
        Name = "ntfy-desktop";
        Styles.Add(new FluentTheme());
        RequestedThemeVariant = ThemeVariant.Dark;
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop) Start(desktop);
        base.OnFrameworkInitializationCompleted();
    }

    void Start(IClassicDesktopStyleApplicationLifetime desktop)
    {
        var settings = MacStore.Load<Settings>("settings.json");
        var feed = MacStore.Load<Feed>("history.json");
        var firstRun = !MacStore.Exists("settings.json");
        if (firstRun)
        {
            MacStore.Save("settings.json", settings);
            if (MacStore.Override is null) MacStore.StartsAtLogin = true;
        }

        if (settings.Upgrade()) MacStore.Save("settings.json", settings);
        feed.Adopt(settings.Server);
        var window = new MainWindow(settings, feed);
        var web = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        web.DefaultRequestHeaders.UserAgent.ParseAdd("ntfy-desktop");
        var pictures = Pictures.Client();
        Popups popups = null!;
        Task<byte[]?> Picture(NtfyMessage m) =>
            Pictures.Fetch(pictures, m, m.Server is null ? null : settings.LoginFor(m.Server)?.Header());
        var buttons = Buttons.Client(confirmed: false);
        var confirmedButtons = Buttons.Client(confirmed: true);
        async void Run(MessageButton button)
        {
            try
            {
                if (!button.IsRequest) { MacStore.OpenLink(button.Url); return; }
                var local = await Buttons.IsLocal(button.Url);
                if (local)
                {
                    var question = $"This message wants to send a request to {new Uri(button.Url).Authority}, on your computer or network.";
                    if (!await ConfirmWindow.Ask(question)) return;
                }
                if (await Buttons.Send(local ? confirmedButtons : buttons, button) is { } error)
                {
                    popups.Show(AlertRouter.Notice($"\"{button.Label}\" did not work", error + ".", 3));
                }
            }
            catch (Exception e) { MacStore.Log(e); }
        }
        popups = new Popups(settings, window.Screens, Picture, Run);
        window.SendRequested += () => new SendWindow(settings, web).ShowDialog(window);
        window.Screens.Changed += (_, _) => popups.Arrange();
        var forwarder = new Forwarder(new HttpClient { Timeout = TimeSpan.FromSeconds(15) });
        var failureShown = false;
        async void Forward(WebhookSetting hook, NtfyMessage message)
        {
            var error = await forwarder.Send(hook.Url, message);
            if (error is null) return;
            var name = Forwarder.Describe(hook.Url, hook.MinPriority);
            MacStore.Log(new IOException($"Webhook {name}: {error}"));
            if (failureShown) return;
            failureShown = true;
            popups.Show(AlertRouter.Notice("A webhook did not receive an alert", $"{name}. {error}.", 4));
        }
        window.TestRequested += priority =>
        {
            var test = Forwarder.TestAlert(priority);
            popups.Show(test);
            failureShown = false;
            foreach (var hook in settings.Webhooks) Forward(hook, test);
        };
        window.WebhooksRequested += () => new WebhookWindow(settings, forwarder).ShowDialog(window);

        var router = new AlertRouter();
        var paused = false;
        var refusalShown = false;
        var offline = new DispatcherTimer { Interval = TimeSpan.FromMinutes(5) };
        offline.Tick += (_, _) =>
        {
            offline.Stop();
            popups.Show(AlertRouter.Notice("Alerts are not arriving", "No connection to the server for 5 minutes.", 4));
        };

        var http = new HttpClient();
        http.DefaultRequestHeaders.UserAgent.ParseAdd("ntfy-desktop/1.0");
        var subscriptions = new Subscriptions(http, feed, settings.Subscriptions);
        subscriptions.Failed += MacStore.Log;
        subscriptions.Connecting += router.NewConnection;
        subscriptions.StatusChanged += text =>
        {
            if (text.StartsWith("Connected") || text == "No topics yet") offline.Stop();
            else if (text != "Connecting…" && !offline.IsEnabled) offline.Start();
            window.SetStatus(text);
        };
        subscriptions.Opened += (server, time) =>
        {
            MacStore.Save("history.json", feed);
            var changed = false;
            foreach (var topic in settings.Topics.Where(t => t.Server == server)) changed |= topic.Connected(time);
            if (changed) MacStore.Save("settings.json", settings);
        };
        subscriptions.Refused += (server, names) =>
        {
            if (refusalShown) return;
            refusalShown = true;
            popups.Show(AlertRouter.Notice("No alerts from some topics",
                $"{server} refused: {string.Join(", ", names)}. Check the login under Servers and logins.", 4));
        };
        subscriptions.Received += (message, missed) =>
        {
            var topic = Topic.Find(settings.Topics, message);
            foreach (var hook in settings.Webhooks)
            {
                if (Webhook.Wants(hook.MinPriority, message, topic)) Forward(hook, message);
            }
            var action = router.Route(message, missed, topic, paused);
            if (action == CatchUpAction.Show) popups.Show(message);
            else if (action == CatchUpAction.Summarize) popups.Show(AlertRouter.Summary());
            MacStore.Save("history.json", feed);
            window.RefreshMessages();
        };
        window.TopicsChanged += () =>
        {
            refusalShown = false;
            subscriptions.Restart();
        };
        window.HistoryCleared += () => MacStore.Save("history.json", feed);
        NetworkChange.NetworkAvailabilityChanged += (_, e) =>
        {
            if (e.IsAvailable) Dispatcher.UIThread.Post(subscriptions.Restart);
        };

        // The Mac app only announces a new version; replacing itself has not been tried on a Mac.
        var own = typeof(App).Assembly.GetName().Version!;
        var updates = new Updates(new HttpClient(), new Version(own.Major, own.Minor, own.Build));
        Version? announced = null;
        async void CheckForUpdate()
        {
            try
            {
                if (await updates.Check() is not { } release || release.Version == announced) return;
                announced = release.Version;
                var notice = AlertRouter.Notice($"Version {release.Version} is available", "Open the link to download it.", 3);
                notice.Click = release.Page;
                popups.Show(notice);
            }
            catch (Exception e) { MacStore.Log(e); }
        }
        var daily = new DispatcherTimer { Interval = TimeSpan.FromDays(1) };
        daily.Tick += (_, _) => CheckForUpdate();
        daily.Start();
        CheckForUpdate();

        var pause = new NativeMenuItem("Pause popups");
        pause.Click += (_, _) =>
        {
            paused = !paused;
            pause.Header = paused ? "Resume popups" : "Pause popups";
        };
        NativeMenuItem Item(string header, Action click)
        {
            var item = new NativeMenuItem(header);
            item.Click += (_, _) => click();
            return item;
        }
        var menu = new NativeMenu
        {
            Item("Open", () => { window.Show(); window.Activate(); }),
            pause,
            Item("Dismiss all popups", popups.DismissAll),
            Item("Quit", () =>
            {
                window.Quitting = true;
                subscriptions.Stop();
                desktop.Shutdown();
            }),
        };
        using var icon = AssetLoader.Open(new Uri("avares://ntfy-desktop/icon.png"));
        TrayIcon.SetIcons(this, [new TrayIcon { Icon = new WindowIcon(icon), ToolTipText = "ntfy-desktop", Menu = menu }]);

        // Started from the UI thread, so every listener event arrives there.
        Dispatcher.UIThread.Post(subscriptions.Restart);
        if (firstRun || desktop.Args?.Contains("--background") != true) window.Show();
    }
}
