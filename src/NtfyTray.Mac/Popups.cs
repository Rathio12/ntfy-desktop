using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;
using NtfyTray.Core;

namespace NtfyDesktop.Mac;

/// <summary>
/// Cards stack in the top-right corner of the chosen screen, where macOS puts notifications.
/// Priority 5 opens a large window in the middle of it instead, one at a time.
/// </summary>
sealed class Popups(Settings settings, Screens screens, Func<NtfyMessage, Task<byte[]?>> picture, Action<MessageButton> run)
{
    readonly PopupStack<NtfyMessage> stack = new() { Rank = m => Math.Max(0, m.Priority - 3) };
    readonly PopupStack<NtfyMessage> urgent = new() { Capacity = 1 };
    readonly Dictionary<NtfyMessage, PopupWindow> windows = [];

    Screen? Target => screens.All.FirstOrDefault(s => s.DisplayName == settings.PopupScreen)
        ?? screens.Primary ?? screens.All.FirstOrDefault();

    public void Show(NtfyMessage message)
    {
        if (message.Priority <= 1) return;
        (message.Priority >= 5 ? urgent : stack).Push(message);
        Arrange();
        Sounds.Play(message.Priority);
    }

    public void DismissAll()
    {
        stack.Clear();
        urgent.Clear();
        Sounds.StopAlarm();
        Arrange();
    }

    public void Arrange()
    {
        if (Target is not { } screen) return;
        var area = screen.WorkingArea; // In pixels, while window sizes are in points.
        int Pixels(double points) => (int)(points * screen.Scaling);
        var tallest = stack.All.Select(PopupWindow.HeightFor).DefaultIfEmpty(PopupWindow.CardHeight).Max();
        stack.Capacity = area.Height / Pixels(tallest + 10);

        foreach (var gone in windows.Keys.Except(stack.Visible.Concat(urgent.Visible)).ToList())
        {
            windows[gone].Close();
            windows.Remove(gone);
        }

        var top = area.Y + Pixels(10);
        foreach (var message in stack.Visible)
        {
            var isNew = !windows.TryGetValue(message, out var window);
            if (isNew) windows[message] = window = new PopupWindow(message, () => Dismiss(message), DismissAll, picture, run);
            window!.Position = new PixelPoint(area.Right - Pixels(PopupWindow.CardWidth + 10), top);
            window.ShowWaiting(message == stack.Visible[^1] ? stack.Waiting : 0);
            if (isNew) window.Show();
            top += Pixels(PopupWindow.HeightFor(message) + 10);
        }

        foreach (var message in urgent.Visible)
        {
            var isNew = !windows.TryGetValue(message, out var window);
            if (isNew) windows[message] = window = new PopupWindow(message, () => Dismiss(message), DismissAll, picture, run);
            window!.Position = new PixelPoint(
                area.X + (area.Width - Pixels(PopupWindow.UrgentWidth)) / 2,
                area.Y + (area.Height - Pixels(PopupWindow.HeightFor(message))) / 2);
            window.ShowWaiting(urgent.Waiting);
            if (isNew) window.Show();
        }
    }

    void Dismiss(NtfyMessage message)
    {
        stack.Remove(message);
        urgent.Remove(message);
        if (!urgent.All.Any()) Sounds.StopAlarm();
        Arrange();
    }
}
