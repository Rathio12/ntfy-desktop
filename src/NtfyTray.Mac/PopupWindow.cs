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

    readonly TextBlock more = Ui.Label("", 12, Ui.Muted);

    public PopupWindow(NtfyMessage m, Action dismiss, Action dismissAll)
    {
        WindowDecorations = WindowDecorations.None;
        Topmost = true;
        ShowInTaskbar = false;
        ShowActivated = false;
        CanResize = false;
        Width = CardWidth;
        Height = CardHeight;
        Background = Ui.Panel;

        var body = Ui.Label(m.Message ?? "", 13, Ui.Muted);
        body.TextWrapping = TextWrapping.Wrap;
        body.MaxLines = 3;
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
        content.Children.Add(Ui.Label(Display.Title(m), 16, bold: true));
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
