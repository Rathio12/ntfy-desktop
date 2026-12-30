using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;
using NtfyTray.Core;

namespace NtfyDesktop.Mac;

/// <summary>Stacks cards in the top-right corner of the chosen screen, where macOS puts notifications.</summary>
sealed class Popups(Settings settings, Screens screens)
{
    readonly PopupStack<NtfyMessage> stack = new() { Rank = m => Math.Max(0, m.Priority - 3) };
    readonly Dictionary<NtfyMessage, PopupWindow> windows = [];

    Screen? Target => screens.All.FirstOrDefault(s => s.DisplayName == settings.PopupScreen)
        ?? screens.Primary ?? screens.All.FirstOrDefault();

    public void Show(NtfyMessage message)
    {
        if (message.Priority <= 1) return;
        stack.Push(message);
        Arrange();
        Sounds.Play(message.Priority);
    }

    public void DismissAll()
    {
        stack.Clear();
        Sounds.StopAlarm();
        Arrange();
    }

    public void Arrange()
    {
        if (Target is not { } screen) return;
        var area = screen.WorkingArea; // In pixels, while window sizes are in points.
        int Pixels(double points) => (int)(points * screen.Scaling);
        stack.Capacity = area.Height / Pixels(PopupWindow.CardHeight + 10);

        foreach (var gone in windows.Keys.Except(stack.Visible).ToList())
        {
            windows[gone].Close();
            windows.Remove(gone);
        }

        var top = area.Y + Pixels(10);
        foreach (var message in stack.Visible)
        {
            var isNew = !windows.TryGetValue(message, out var window);
            if (isNew) windows[message] = window = new PopupWindow(message, () => Dismiss(message), DismissAll);
            window!.Position = new PixelPoint(area.Right - Pixels(PopupWindow.CardWidth + 10), top);
            window.ShowWaiting(message == stack.Visible[^1] ? stack.Waiting : 0);
            if (isNew) window.Show();
            top += Pixels(PopupWindow.CardHeight + 10);
        }
    }

    void Dismiss(NtfyMessage message)
    {
        stack.Remove(message);
        if (!stack.All.Any(m => m.Priority >= 5)) Sounds.StopAlarm();
        Arrange();
    }
}
