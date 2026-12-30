using NtfyTray.Core;

namespace NtfyTray;

/// <summary>
/// Cards stack in the bottom-right corner of the chosen screen. Priority 5 opens a large window in
/// the middle of it instead, one at a time.
/// </summary>
sealed class Popups(Settings settings, Func<NtfyMessage, Task<byte[]?>> picture, Action<MessageButton> run)
{
    readonly PopupStack<NtfyMessage> stack = new() { Rank = m => Math.Max(0, m.Priority - 3) };
    readonly PopupStack<NtfyMessage> urgent = new() { Capacity = 1 };
    readonly Dictionary<NtfyMessage, PopupForm> forms = [];

    /// <summary>The chosen screen, or the main one if it is not plugged in.</summary>
    Screen Target => Screen.AllScreens.FirstOrDefault(s => s.DeviceName == settings.PopupScreen)
        ?? Screen.PrimaryScreen ?? Screen.AllScreens[0];

    public bool IsEmpty => forms.Count == 0;

    public void Show(NtfyMessage message)
    {
        if (message.Priority <= 1) return; // Minimum priority never pops up, as on the phone.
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

    /// <summary>Recreates the cards, for when the chosen screen or the monitor layout changes.</summary>
    public void Move()
    {
        foreach (var form in forms.Values) form.Dispose();
        forms.Clear();
        Arrange();
    }

    void Arrange()
    {
        var screen = Target;
        var area = screen.WorkingArea;
        Sync(screen);
        if (stack.Visible.Count > 0)
        {
            // The card height depends on the screen's scaling, known once a card exists.
            var sample = stack.Visible.Select(m => forms[m]).MaxBy(f => f.Height)!;
            var capacity = area.Height / (sample.Height + Gap(sample));
            if (capacity != stack.Capacity)
            {
                stack.Capacity = capacity;
                Sync(screen);
            }
        }

        var bottom = area.Bottom;
        foreach (var message in stack.Visible)
        {
            var form = forms[message];
            bottom -= form.Height + Gap(form);
            form.Location = new Point(area.Right - form.Width - Gap(form), bottom);
            form.ShowWaiting(message == stack.Visible[^1] ? stack.Waiting : 0);
            if (!form.Visible) form.Show();
        }

        foreach (var message in urgent.Visible)
        {
            var form = forms[message];
            form.Location = new Point(area.X + (area.Width - form.Width) / 2, area.Y + (area.Height - form.Height) / 2);
            form.ShowWaiting(urgent.Waiting);
            if (!form.Visible) form.Show();
        }
    }

    static int Gap(PopupForm form) => 10 * form.DeviceDpi / 96;

    void Sync(Screen screen)
    {
        var shown = stack.Visible.Concat(urgent.Visible).ToList();
        foreach (var gone in forms.Keys.Except(shown).ToList())
        {
            forms[gone].Dispose();
            forms.Remove(gone);
        }
        foreach (var message in shown.Where(m => !forms.ContainsKey(m)))
        {
            var form = new PopupForm(message, screen, picture, run);
            form.Dismissed += () =>
            {
                stack.Remove(message);
                urgent.Remove(message);
                // Dismissing the last urgent window also silences the alarm.
                if (!urgent.All.Any()) Sounds.StopAlarm();
                Arrange();
            };
            form.DismissedAll += DismissAll;
            forms[message] = form;
        }
    }
}
