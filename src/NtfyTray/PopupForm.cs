using System.Diagnostics;
using NtfyTray.Core;

namespace NtfyTray;

/// <summary>One notification card. It stays until clicked and never takes keyboard focus.</summary>
sealed class PopupForm : Form
{
    public const int LogicalWidth = 380;
    public const int LogicalHeight = 156;
    const int UrgentWidth = 560, UrgentHeight = 300;

    readonly Label more = new() { TextAlign = ContentAlignment.MiddleRight };
    // Shared by all cards: disposing a form does not dispose the fonts given to its controls.
    static readonly Dictionary<(string, float), Font> Fonts = [];

    public event Action? Dismissed;
    public event Action? DismissedAll;

    public PopupForm(NtfyMessage m, Screen screen)
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        BackColor = Theme.Panel;
        Location = screen.WorkingArea.Location;
        _ = Handle; // Created on the target screen, so DeviceDpi is that screen's.

        var scale = DeviceDpi / 96f;
        int S(int value) => (int)Math.Round(value * scale);
        var urgent = m.Priority >= 5;
        Size = urgent ? new Size(S(UrgentWidth), S(UrgentHeight)) : new Size(S(LogicalWidth), S(LogicalHeight));
        Theme.Frame(this, urgent ? Theme.Urgent : Theme.Line);
        Font Face(string family, int size)
        {
            var key = (family, size * scale);
            if (!Fonts.TryGetValue(key, out var font)) Fonts[key] = font = new Font(family, key.Item2, GraphicsUnit.Pixel);
            return font;
        }

        var link = new[] { m.Click }
            .Concat(m.Actions?.Where(a => a.Action == "view").Select(a => a.Url) ?? [])
            .Append(m.Attachment?.Url)
            .FirstOrDefault(Display.IsWebLink);

        if (urgent)
        {
            var bar = new Panel { Bounds = new Rectangle(0, 0, Width, S(8)), BackColor = Theme.Urgent };
            var heading = Line("Urgent alert", Face(Theme.HeadingFamily, 15), Theme.Urgent, new Rectangle(S(28), S(24), S(300), S(22)));
            var subject = Line(Display.Title(m), Face(Theme.HeadingFamily, 26), Theme.Text, new Rectangle(S(28), S(52), S(504), S(38)));
            var text = Line(m.Message ?? "", Face(Theme.BodyFamily, 17), Theme.Text, new Rectangle(S(28), S(98), S(504), S(112)));
            var from = Line($"{m.Topic}, {DateTimeOffset.FromUnixTimeSeconds(m.Time).LocalDateTime:t}",
                Face(Theme.BodyFamily, 13), Theme.Muted, new Rectangle(S(28), S(214), S(360), S(20)));
            more.Bounds = new Rectangle(S(390), S(214), S(142), S(20));
            more.Font = Face(Theme.BodyFamily, 13);
            more.ForeColor = Theme.Muted;
            var dismiss = new FlatButton { Text = "Dismiss", Primary = true, Font = Face(Theme.BodyFamily, 15), Bounds = new Rectangle(S(412), S(244), S(120), S(40)), TabStop = false };
            dismiss.Click += (_, _) => Dismissed?.Invoke();
            Controls.AddRange([bar, heading, subject, text, from, more, dismiss]);
            if (link is not null) Controls.Add(OpenButton(link, Face(Theme.BodyFamily, 15), new Rectangle(S(280), S(244), S(120), S(40))));
            CloseOnClick(this, bar, heading, subject, text, from, more);
            return;
        }

        var stripe = new Panel
        {
            Bounds = new Rectangle(0, 0, S(5), Height),
            BackColor = Theme.PriorityColor(m.Priority),
        };
        var title = Line(Display.Title(m), Face(Theme.HeadingFamily, 17), Theme.Text, new Rectangle(S(20), S(14), S(310), S(26)));
        var body = Line(m.Message ?? "", Face(Theme.BodyFamily, 14), Theme.Muted, new Rectangle(S(20), S(46), S(340), S(58)));
        var topic = Line(m.Topic, Face(Theme.BodyFamily, 12), Theme.Accent, new Rectangle(S(20), S(112), S(160), S(18)));
        var time = Line(DateTimeOffset.FromUnixTimeSeconds(m.Time).LocalDateTime.ToString("t") +
                (m.Priority >= 5 ? "  Urgent" : m.Priority == 4 ? "  High priority" : ""),
            Face(Theme.BodyFamily, 12), m.Priority >= 4 ? Theme.Urgent : Theme.Muted, new Rectangle(S(20), S(130), S(140), S(18)));

        var close = new FlatButton { Text = "✕", Font = Face(Theme.BodyFamily, 13), Bounds = new Rectangle(S(340), S(12), S(28), S(28)), TabStop = false };
        close.Click += (_, _) => Dismissed?.Invoke();
        Controls.AddRange([stripe, close, title, body, topic, time]);

        more.Bounds = new Rectangle(S(160), S(116), S(100), S(30));
        more.Font = Face(Theme.BodyFamily, 12);
        more.ForeColor = Theme.Muted;
        Controls.Add(more);

        if (link is not null) Controls.Add(OpenButton(link, Face(Theme.BodyFamily, 13), new Rectangle(S(270), S(114), S(96), S(32))));

        CloseOnClick(this, stripe, title, body, topic, time, more);
    }

    FlatButton OpenButton(string link, Font font, Rectangle bounds)
    {
        var open = new FlatButton { Text = "Open link", Primary = true, Font = font, Bounds = bounds, TabStop = false };
        open.Click += (_, _) =>
        {
            Process.Start(new ProcessStartInfo(link) { UseShellExecute = true });
            Dismissed?.Invoke();
        };
        return open;
    }

    /// <summary>A click anywhere else dismisses the card; a right click dismisses every card.</summary>
    void CloseOnClick(params Control[] controls)
    {
        foreach (var control in controls)
        {
            control.MouseClick += (_, e) =>
            {
                if (e.Button == MouseButtons.Right) DismissedAll?.Invoke();
                else Dismissed?.Invoke();
            };
        }
    }

    public void ShowWaiting(int count) => more.Text = count > 0 ? $"+{count} waiting" : "";

    static Label Line(string text, Font font, Color color, Rectangle bounds) =>
        new() { Text = text, Font = font, ForeColor = color, Bounds = bounds, AutoEllipsis = true, UseMnemonic = false };

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            const int Topmost = 0x8, ToolWindow = 0x80, NoActivate = 0x08000000;
            var cp = base.CreateParams;
            cp.ExStyle |= Topmost | ToolWindow | NoActivate;
            return cp;
        }
    }
}
