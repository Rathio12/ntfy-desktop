using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using NtfyTray.Core;

namespace NtfyDesktop.Mac;

/// <summary>One alert card. It stays until clicked and does not take focus.</summary>
sealed class PopupWindow : Window
{
    public const int CardWidth = 380;
    public const int CardHeight = 150;
    public const int UrgentWidth = 560, UrgentHeight = 300;

    readonly TextBlock more = Ui.Label("", 12, Ui.Muted);

    public const int ButtonRow = 44, PictureRow = 160;

    /// <summary>Room for a picture and buttons is set aside before the picture has arrived.</summary>
    public static int HeightFor(NtfyMessage m) => (m.Priority >= 5 ? UrgentHeight : CardHeight) +
        (Pictures.CanPreview(m) ? PictureRow : 0) + (Buttons.For(m).Count > 0 ? ButtonRow : 0);

    public PopupWindow(NtfyMessage m, Action dismiss, Action dismissAll, Func<NtfyMessage, Task<byte[]?>> picture, Action<MessageButton> run)
    {
        WindowDecorations = WindowDecorations.None;
        Topmost = true;
        ShowInTaskbar = false;
        ShowActivated = false;
        CanResize = false;
        var urgent = m.Priority >= 5;
        Width = urgent ? UrgentWidth : CardWidth;
        Height = HeightFor(m);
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
        DockPanel.SetDock(more, Dock.Right);
        footer.Children.Add(more);
        footer.Children.Add(Ui.Label(
            $"{Display.Source(m)}  {DateTimeOffset.FromUnixTimeSeconds(m.Time).LocalDateTime:t}{note}", 12,
            m.Priority >= 4 ? Ui.Urgent : Ui.Muted));

        var content = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto,Auto,Auto"), RowSpacing = 6 };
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
        if (Pictures.CanPreview(m))
        {
            var image = new Image { Height = PictureRow - 12, Stretch = Stretch.Uniform };
            Grid.SetRow(image, 2);
            content.Children.Add(image);
            Load(image, picture(m));
        }
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        foreach (var button in Buttons.For(m).Take(4))
        {
            row.Children.Add(Ui.Button(button.Label, () =>
            {
                run(button);
                if (button.Clear) dismiss();
            }));
        }
        Grid.SetRow(row, 3);
        content.Children.Add(row);
        Grid.SetRow(footer, 4);
        content.Children.Add(footer);
        Content = Ui.Card(m.Priority, content);

        // A click anywhere dismisses the card; a right click dismisses every card.
        PointerReleased += (_, e) =>
        {
            if (e.InitialPressMouseButton == MouseButton.Right) dismissAll();
            else dismiss();
        };
    }

    static async void Load(Image image, Task<byte[]?> loading)
    {
        if (await loading is not { } bytes) return;
        try { image.Source = new Bitmap(new MemoryStream(bytes)); }
        catch (Exception e) { MacStore.Log(e); } // Not an image after all.
    }

    public void ShowWaiting(int count) => more.Text = count > 0 ? $"+{count} waiting  " : "";
}
