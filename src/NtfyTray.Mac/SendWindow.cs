using Avalonia;
using Avalonia.Controls;
using NtfyTray.Core;

namespace NtfyDesktop.Mac;

/// <summary>Write a message and publish it to one of your topics.</summary>
sealed class SendWindow : Window
{
    public SendWindow(Settings settings, HttpClient http)
    {
        Title = "Send message";
        Width = 480;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        Background = Ui.Ground;

        var topics = settings.Topics.ToArray();
        var to = new ComboBox
        {
            ItemsSource = topics.Select(t => $"{t.Name}  on {Ui.Host(t.Server ?? settings.Server)}").ToList(),
            SelectedIndex = topics.Length > 0 ? 0 : -1,
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch,
        };
        var title = new TextBox { PlaceholderText = "Title (optional)" };
        var message = new TextBox { PlaceholderText = "Message", AcceptsReturn = true, Height = 110 };
        var priority = new ComboBox { ItemsSource = new[] { "1 min", "2 low", "3 default", "4 high", "5 urgent" }, SelectedIndex = 2 };
        var tags = new TextBox { PlaceholderText = "Tags, such as warning, disk (optional)" };
        var link = new TextBox { PlaceholderText = "Link to open (optional)" };
        var result = Ui.Label("", 13, Ui.Muted);

        async void Send()
        {
            result.Foreground = Ui.Urgent;
            if (to.SelectedIndex < 0) { result.Text = "Add a topic first."; return; }
            if (string.IsNullOrWhiteSpace(message.Text)) { result.Text = "Write a message first."; return; }
            var topic = topics[to.SelectedIndex];
            var server = topic.Server ?? settings.Server;
            result.Foreground = Ui.Muted;
            result.Text = "Sending…";
            var error = await Publisher.Send(http, server, settings.LoginFor(server)?.Header(),
                new Draft(topic.Name, message.Text, title.Text, priority.SelectedIndex + 1, tags.Text, link.Text));
            result.Foreground = error is null ? Ui.Accent : Ui.Urgent;
            result.Text = error is null ? "Sent." : $"Not sent. {error}.";
            if (error is null) message.Text = "";
        }

        Content = new StackPanel
        {
            Margin = new Thickness(16),
            Spacing = 10,
            Children = { to, title, message, priority, tags, link, Ui.Button("Send", Send), result },
        };
    }
}
