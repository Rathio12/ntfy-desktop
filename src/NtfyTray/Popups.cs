using NtfyTray.Core;

namespace NtfyTray;

/// <summary>Stacks the popup cards in the bottom-right corner of one chosen screen.</summary>
sealed class Popups(Settings settings)
{
    readonly PopupStack<NtfyMessage> stack = new() { Rank = m => Math.Max(0, m.Priority - 3) };
    readonly Dictionary<NtfyMessage, PopupForm> forms = [];

    /// <summary>The chosen screen, or the main one if it is not plugged in.</summary>
    Screen Target => Screen.AllScreens.FirstOrDefault(s => s.DeviceName == settings.PopupScreen)
        ?? Screen.PrimaryScreen ?? Screen.AllScreens[0];

    public void Show(NtfyMessage message)
    {
        if (message.Priority <= 1) return; // Minimum priority never pops up, as on the phone.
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
        if (forms.Count > 0)
        {
            // The card height depends on the screen's scaling, known once a card exists.
            var sample = forms.Values.First();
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
    }

    static int Gap(PopupForm form) => 10 * form.DeviceDpi / 96;

    void Sync(Screen screen)
    {
        foreach (var gone in forms.Keys.Except(stack.Visible).ToList())
        {
            forms[gone].Dispose();
            forms.Remove(gone);
        }
        foreach (var message in stack.Visible.Where(m => !forms.ContainsKey(m)))
        {
            var form = new PopupForm(message, screen);
            form.Dismissed += () =>
            {
                stack.Remove(message);
                // Dismissing the last priority 5 popup also silences the alarm.
                if (!stack.All.Any(m => m.Priority >= 5)) Sounds.StopAlarm();
                Arrange();
            };
            form.DismissedAll += DismissAll;
            forms[message] = form;
        }
    }
}
