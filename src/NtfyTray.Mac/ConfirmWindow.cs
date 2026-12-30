using Avalonia;
using Avalonia.Controls;

namespace NtfyDesktop.Mac;

/// <summary>A yes or no question; closing it means no.</summary>
static class ConfirmWindow
{
    public static Task<bool> Ask(string question)
    {
        var answer = new TaskCompletionSource<bool>();
        var window = new Window
        {
            Title = "ntfy-desktop",
            Width = 420,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            Topmost = true,
            Background = Ui.Ground,
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
        };
        void Choose(bool yes)
        {
            answer.TrySetResult(yes);
            window.Close();
        }
        var text = Ui.Label(question, 13);
        text.TextWrapping = Avalonia.Media.TextWrapping.Wrap;
        window.Content = new StackPanel
        {
            Margin = new Thickness(16),
            Spacing = 12,
            Children =
            {
                text,
                new StackPanel
                {
                    Orientation = Avalonia.Layout.Orientation.Horizontal,
                    Spacing = 8,
                    Children = { Ui.Button("Don't send", () => Choose(false)), Ui.Button("Send it", () => Choose(true)) },
                },
            },
        };
        window.Closed += (_, _) => answer.TrySetResult(false);
        window.Show();
        return answer.Task;
    }
}
