using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using NtfyTray.Core;

namespace NtfyDesktop.Mac;

/// <summary>One alert card. It stays until clicked and does not take focus.</summary>
sealed class PopupWindow : Window
{
    public const int CardWidth = 380;
    public const int CardHeight = 150;
    public const int UrgentWidth = 560, UrgentHeight = 300;

    readonly TextBlock more = Ui.Label("", 12, Ui.Muted);

    public PopupWindow(NtfyMessage m, Action dismiss, Action dismissAll)
    {
        WindowDecorations = WindowDecorations.None;
        Topmost = true;
        ShowInTaskbar = false;
        ShowActivated = false;
        CanResize = false;
        var urgent = m.Priority >= 5;
        Width = urgent ? UrgentWidth : CardWidth;
        Height = urgent ? UrgentHeight : CardHeight;
        Background = Ui.Panel;

        var body = Ui.Label(m.Message ?? "", 13, Ui.Muted);
        body.TextWrapping = TextWrapping.Wrap;
        body.MaxLines = urgent ? 6 : 3;
        if (urgent)
        {
            body.FontSize = 17;
            body.Foreground = Ui.Text;
        }
        var note = m.Priority >= 5 ? "  Urgent" : m.Priority == 4 ? "  High priority" : "";

        var footer = new DockPanel();
        var link = new[] { m.Click }
            .Concat(m.Actions?.Where(a => a.Action == "view").Select(a => a.Url) ?? [])
            .Append(m.Attachment?.Url)
            .FirstOrDefault(Display.IsWebLink);
        if (link is not null)
        {
            var open = Ui.Button("Open link", () =>
            {
                MacStore.OpenLink(link);
                dismiss();
            });
            DockPanel.SetDock(open, Dock.Right);
            footer.Children.Add(open);
        }
        DockPanel.SetDock(more, Dock.Right);
        footer.Children.Add(more);
        footer.Children.Add(Ui.Label(
            $"{m.Topic}  {DateTimeOffset.FromUnixTimeSeconds(m.Time).LocalDateTime:t}{note}", 12,
            m.Priority >= 4 ? Ui.Urgent : Ui.Muted));

        var content = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto"), RowSpacing = 6 };
        var title = Ui.Label(Display.Title(m), urgent ? 26 : 16, bold: true);
        if (urgent)
        {
            var dismissButton = Ui.Button("Dismiss", dismiss);
            DockPanel.SetDock(dismissButton, Dock.Right);
            footer.Children.Insert(0, dismissButton);
            content.Children.Add(new StackPanel { Children = { Ui.Label("Urgent alert", 15, Ui.Urgent, bold: true), title } });
        }
        else content.Children.Add(title);
        Grid.SetRow(body, 1);
        content.Children.Add(body);
        Grid.SetRow(footer, 2);
        content.Children.Add(footer);
        Content = Ui.Card(m.Priority, content);

        // A click anywhere dismisses the card; a right click dismisses every card.
        PointerReleased += (_, e) =>
        {
            if (e.InitialPressMouseButton == MouseButton.Right) dismissAll();
            else dismiss();
        };
    }

    public void ShowWaiting(int count) => more.Text = count > 0 ? $"+{count} waiting  " : "";
}
