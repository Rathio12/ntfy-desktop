using Avalonia;
using Avalonia.Controls;
using NtfyTray.Core;

namespace NtfyDesktop.Mac;

/// <summary>Add and remove webhooks, and check that they receive.</summary>
sealed class WebhookWindow : Window
{
    static readonly (string Label, int Priority)[] Levels =
        [("All priorities", 1), ("Priority 3 and up", 3), ("Priority 4 and up", 4), ("Priority 5 only", 5)];

    readonly Settings settings;
    readonly Forwarder forwarder;
    readonly ListBox list = new() { Height = 160 };
    readonly TextBox address = new() { PasswordChar = '•', PlaceholderText = "https://…" };
    readonly ComboBox level = new() { ItemsSource = Levels.Select(l => l.Label).ToList(), SelectedIndex = 0 };
    readonly TextBlock result = Ui.Label("", 13, Ui.Muted);

    public WebhookWindow(Settings settings, Forwarder forwarder)
    {
        this.settings = settings;
        this.forwarder = forwarder;
        Title = "Webhooks";
        Width = 520;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        Background = Ui.Ground;

        var row = new StackPanel
        {
            Orientation = Avalonia.Layout.Orientation.Horizontal,
            Spacing = 8,
            Children = { level, Ui.Button("Add and send test", Add) },
        };
        var buttons = new StackPanel
        {
            Orientation = Avalonia.Layout.Orientation.Horizontal,
            Spacing = 8,
            Children = { Ui.Button("Send test", TestSelected), Ui.Button("Remove", Remove) },
        };
        var help = Ui.Label("Alerts are also posted to these addresses.", 13, Ui.Muted);
        Content = new StackPanel { Margin = new Thickness(16), Spacing = 10, Children = { help, address, row, list, buttons, result } };
        Fill();
    }

    void Add()
    {
        var url = address.Text?.Trim() ?? "";
        if (!Display.IsWebLink(url))
        {
            result.Text = "Enter a web address that starts with https://";
            return;
        }
        var hook = new WebhookSetting { Url = url, MinPriority = Levels[level.SelectedIndex].Priority };
        settings.Webhooks.Add(hook);
        address.Text = "";
        Save();
        Test(hook);
    }

    void TestSelected()
    {
        if (list.SelectedIndex >= 0) Test(settings.Webhooks[list.SelectedIndex]);
        else result.Text = "Select a webhook first.";
    }

    async void Test(WebhookSetting hook)
    {
        result.Foreground = Ui.Muted;
        result.Text = "Sending test alert…";
        var error = await forwarder.Send(hook.Url, Forwarder.TestAlert(3));
        result.Foreground = error is null ? Ui.Accent : Ui.Urgent;
        result.Text = error is null ? "Test alert delivered." : $"Not delivered. {error}.";
    }

    void Remove()
    {
        if (list.SelectedIndex < 0) return;
        settings.Webhooks.RemoveAt(list.SelectedIndex);
        Save();
    }

    void Save()
    {
        MacStore.Save("settings.json", settings);
        Fill();
    }

    void Fill() => list.ItemsSource = settings.Webhooks.Select(h => Forwarder.Describe(h.Url, h.MinPriority)).ToList();
}
