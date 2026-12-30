using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace NtfyDesktop.Mac;

/// <summary>Colours and small builders shared by the windows; same palette as on Windows.</summary>
static class Ui
{
    public static readonly IBrush Ground = Brush.Parse("#161C1E");
    public static readonly IBrush Panel = Brush.Parse("#1D2527");
    public static readonly IBrush Text = Brush.Parse("#E8EFEE");
    public static readonly IBrush Muted = Brush.Parse("#92A4A6");
    public static readonly IBrush Accent = Brush.Parse("#4EBEA6");
    public static readonly IBrush Urgent = Brush.Parse("#F47663");
    public static readonly IBrush Low = Brush.Parse("#354246");

    public static string Host(string server) => server.StartsWith("https://") ? server[8..] : server;

    public static IBrush Priority(int priority) => priority >= 4 ? Urgent : priority <= 2 ? Low : Accent;

    public static TextBlock Label(string text, double size = 13, IBrush? color = null, bool bold = false) => new()
    {
        Text = text,
        FontSize = size,
        Foreground = color ?? Text,
        FontWeight = bold ? FontWeight.SemiBold : FontWeight.Normal,
        TextTrimming = TextTrimming.CharacterEllipsis,
        VerticalAlignment = VerticalAlignment.Center,
    };

    public static Button Button(string text, Action click)
    {
        var button = new Button { Content = text };
        button.Click += (_, _) => click();
        return button;
    }

    /// <summary>A card with the priority colour down its left edge.</summary>
    public static Border Card(int priority, Control content) => new()
    {
        Background = Panel,
        BorderBrush = Priority(priority),
        BorderThickness = new Thickness(5, 0, 0, 0),
        CornerRadius = new CornerRadius(8),
        Padding = new Thickness(14, 10),
        Child = content,
    };
}
