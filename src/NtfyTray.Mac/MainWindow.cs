using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform;
using NtfyTray.Core;

namespace NtfyDesktop.Mac;

/// <summary>Topics and settings on the left, message history on the right.</summary>
sealed class MainWindow : Window
{
    readonly Settings settings;
    readonly Feed feed;
    readonly StackPanel topics = new() { Spacing = 4 };
    readonly ListBox messages = new() { Background = Brushes.Transparent };
    readonly TextBlock status = Ui.Label("Starting…", 12, Ui.Muted);
    readonly TextBox name = new() { PlaceholderText = "Topic name" };
    readonly ComboBox serverList = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    string[] servers = [];

    public event Action? TopicsChanged;
    public event Action? HistoryCleared;
    public event Action<int>? TestRequested;
    public event Action? WebhooksRequested;
    public event Action? SendRequested;
    public bool Quitting { get; set; }

    public MainWindow(Settings settings, Feed feed)
    {
        this.settings = settings;
        this.feed = feed;
        Title = "ntfy-desktop";
        using (var icon = AssetLoader.Open(new Uri("avares://ntfy-desktop/icon.png"))) Icon = new WindowIcon(icon);
        Width = 900;
        Height = 620;
        Background = Ui.Ground;

        var layout = new Grid { ColumnDefinitions = new ColumnDefinitions("280,*") };
        layout.Children.Add(Sidebar());
        var content = Content_();
        Grid.SetColumn(content, 1);
        layout.Children.Add(content);
        Content = layout;
        RefreshTopics();
        RefreshMessages();
    }

    Control Sidebar()
    {
        name.KeyDown += (_, e) => { if (e.Key == Key.Enter) AddTopic(); };
        var add = Ui.Button("Add", AddTopic);
        DockPanel.SetDock(add, Dock.Right);
        var entry = new DockPanel();
        entry.Children.Add(add);
        entry.Children.Add(name);

        var screen = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch };
        var names = Screens.All.Select(s => s.DisplayName).ToList();
        screen.ItemsSource = names.Select((_, i) => $"Popups on screen {i + 1}").Prepend("Popups on the main screen").ToList();
        screen.SelectedIndex = names.IndexOf(settings.PopupScreen) + 1;
        screen.SelectionChanged += (_, _) =>
        {
            settings.PopupScreen = screen.SelectedIndex > 0 ? names[screen.SelectedIndex - 1] : null;
            MacStore.Save("settings.json", settings);
        };

        var login = new ToggleSwitch
        {
            OnContent = "Start at login", OffContent = "Start at login",
            IsChecked = MacStore.StartsAtLogin, IsEnabled = MacStore.Override is null,
        };
        login.IsCheckedChanged += (_, _) => MacStore.StartsAtLogin = login.IsChecked == true;

        var logins = Ui.Button("Servers and logins…", EditServers);

        var tests = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        tests.Children.Add(Ui.Button("Test popup", () => TestRequested?.Invoke(3)));
        tests.Children.Add(Ui.Button("Test alarm", () => TestRequested?.Invoke(5)));

        var hooks = Ui.Button("Webhooks…", () => WebhooksRequested?.Invoke());
        var bottom = new StackPanel { Spacing = 8, Children = { screen, login, logins, hooks, tests } };
        var heading = Ui.Label("Topics", 18, bold: true);
        RefreshServers();
        var panel = new DockPanel { Margin = new Thickness(14) };
        foreach (var (control, dock) in new (Control, Dock)[] { (heading, Dock.Top), (entry, Dock.Top), (serverList, Dock.Top), (bottom, Dock.Bottom) })
        {
            control.Margin = new Thickness(0, 0, 0, 10);
            DockPanel.SetDock(control, dock);
            panel.Children.Add(control);
        }
        panel.Children.Add(new ScrollViewer { Content = topics });
        return new Border { Background = Ui.Panel, Child = panel };
    }

    Control Content_()
    {
        var clear = Ui.Button("Clear history", () =>
        {
            feed.Clear();
            RefreshMessages();
            HistoryCleared?.Invoke();
        });
        DockPanel.SetDock(clear, Dock.Right);
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
        header.Children.Add(clear);
        var send = Ui.Button("Send message…", () => SendRequested?.Invoke());
        send.Margin = new Thickness(0, 0, 8, 0);
        DockPanel.SetDock(send, Dock.Right);
        header.Children.Add(send);
        header.Children.Add(new StackPanel { Children = { Ui.Label("Messages", 18, bold: true), status } });

        messages.ItemTemplate = new FuncDataTemplate<NtfyMessage>((m, _) =>
        {
            if (m is null) return null;
            var time = DateTimeOffset.FromUnixTimeSeconds(m.Time).LocalDateTime;
            var text = Ui.Label(m.Message ?? "", 13, Ui.Muted);
            text.TextWrapping = TextWrapping.Wrap;
            var card = Ui.Card(m.Priority, new StackPanel
            {
                Spacing = 4,
                Children =
                {
                    Ui.Label(Display.Title(m), 14, bold: true),
                    text,
                    Ui.Label($"{m.Topic}  {time:g}", 12, Ui.Accent),
                },
            });
            card.Margin = new Thickness(0, 3);
            return card;
        });
        messages.DoubleTapped += (_, _) =>
        {
            if (messages.SelectedItem is not NtfyMessage m) return;
            var link = new[] { m.Click }
                .Concat(m.Actions?.Where(a => a.Action == "view").Select(a => a.Url) ?? [])
                .Append(m.Attachment?.Url)
                .FirstOrDefault(Display.IsWebLink);
            if (link is not null) MacStore.OpenLink(link);
        };

        var panel = new DockPanel { Margin = new Thickness(16) };
        DockPanel.SetDock(header, Dock.Top);
        panel.Children.Add(header);
        panel.Children.Add(messages);
        return panel;
    }

    public void SetStatus(string text) => status.Text = text;

    public void RefreshMessages() => messages.ItemsSource = feed.Messages.ToList();

    void RefreshTopics()
    {
        topics.Children.Clear();
        foreach (var topic in settings.Topics)
        {
            var on = new ToggleSwitch { OnContent = "", OffContent = "", IsChecked = !topic.Muted };
            on.IsCheckedChanged += (_, _) =>
            {
                topic.Muted = on.IsChecked != true;
                MacStore.Save("settings.json", settings);
            };
            var remove = Ui.Button("✕", () =>
            {
                settings.Topics.Remove(topic);
                RefreshTopics();
                Changed();
            });
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto"), ColumnSpacing = 6 };
            row.Children.Add(Ui.Label(topic.Server is null or Servers.Default ? topic.Name : $"{topic.Name}  ({Ui.Host(topic.Server)})"));
            Grid.SetColumn(on, 1);
            row.Children.Add(on);
            Grid.SetColumn(remove, 2);
            row.Children.Add(remove);
            topics.Children.Add(row);
        }
    }

    void AddTopic()
    {
        var value = name.Text?.Trim() ?? "";
        if (!Feed.IsValidTopic(value))
        {
            SetStatus("Topic names use 1 to 64 letters, numbers, - or _.");
            return;
        }
        var server = servers[serverList.SelectedIndex];
        if (!settings.Topics.Any(t => t.Name == value && t.Server == server))
        {
            settings.Topics.Add(new Topic { Name = value, Server = server, IsNew = true });
            RefreshTopics();
            Changed();
        }
        name.Text = "";
    }

    void RefreshServers()
    {
        servers = settings.KnownServers();
        serverList.ItemsSource = servers.Select(s => $"On {Ui.Host(s)}").ToList();
        serverList.SelectedIndex = Math.Max(0, Array.IndexOf(servers, settings.Server));
    }

    async void EditServers()
    {
        var dialog = new ServerWindow(settings);
        await dialog.ShowDialog(this);
        RefreshServers();
        if (dialog.Changed) Changed();
    }

    void Changed()
    {
        MacStore.Save("settings.json", settings);
        TopicsChanged?.Invoke();
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        // Closing the window keeps the app running in the menu bar.
        if (!Quitting && e.CloseReason == WindowCloseReason.WindowClosing)
        {
            e.Cancel = true;
            Hide();
        }
        base.OnClosing(e);
    }
}
