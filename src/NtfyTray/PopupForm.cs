using NtfyTray.Core;

namespace NtfyTray;

/// <summary>One notification card. It stays until clicked and never takes keyboard focus.</summary>
sealed class PopupForm : Form
{
    public const int LogicalWidth = 380;
    public const int LogicalHeight = 156;
    const int UrgentWidth = 560, UrgentHeight = 300;
    const int ButtonRow = 44, PictureRow = 160;

    readonly Label more = new() { TextAlign = ContentAlignment.MiddleRight };
    // Shared by all cards: disposing a form does not dispose the fonts given to its controls.
    static readonly Dictionary<(string, float), Font> Fonts = [];

    public event Action? Dismissed;
    public event Action? DismissedAll;

    public PopupForm(NtfyMessage m, Screen screen, Func<NtfyMessage, Task<byte[]?>> picture, Action<MessageButton> run)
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
        // Room for a picture and a row of buttons is set aside before the picture has arrived.
        var buttons = Buttons.For(m).Take(4).ToList();
        var pictured = Pictures.CanPreview(m);
        var baseWidth = urgent ? UrgentWidth : LogicalWidth;
        var top = urgent ? UrgentHeight : LogicalHeight; // Where the extra rows begin.
        var extra = (pictured ? PictureRow : 0) + (buttons.Count > 0 ? ButtonRow : 0);
        Size = new Size(S(baseWidth), S(top + extra));
        Theme.Frame(this, urgent ? Theme.Urgent : Theme.Line);
        Font Face(string family, int size)
        {
            var key = (family, size * scale);
            if (!Fonts.TryGetValue(key, out var font)) Fonts[key] = font = new Font(family, key.Item2, GraphicsUnit.Pixel);
            return font;
        }

        void Extras(int left, int width)
        {
            var y = S(top);
            if (pictured)
            {
                var box = new PictureBox
                {
                    Bounds = new Rectangle(left, y, width, S(PictureRow - 12)), SizeMode = PictureBoxSizeMode.Zoom, BackColor = Theme.Raised,
                };
                Controls.Add(box);
                CloseOnClick(box);
                LoadPicture(box, picture(m));
                y += S(PictureRow);
            }
            if (buttons.Count == 0) return;
            var each = (width - S(8) * (buttons.Count - 1)) / buttons.Count;
            for (var i = 0; i < buttons.Count; i++)
            {
                var button = buttons[i];
                var control = new FlatButton
                {
                    Text = button.Label, Primary = i == 0, Font = Face(Theme.BodyFamily, 13), TabStop = false,
                    Bounds = new Rectangle(left + i * (each + S(8)), y, each, S(32)),
                };
                control.Click += (_, _) =>
                {
                    run(button);
                    if (button.Clear) Dismissed?.Invoke();
                };
                Controls.Add(control);
            }
        }

        if (urgent)
        {
            var bar = new Panel { Bounds = new Rectangle(0, 0, Width, S(8)), BackColor = Theme.Urgent };
            var heading = Line("Urgent alert", Face(Theme.HeadingFamily, 15), Theme.Urgent, new Rectangle(S(28), S(24), S(300), S(22)));
            var subject = Line(Display.Title(m), Face(Theme.HeadingFamily, 26), Theme.Text, new Rectangle(S(28), S(52), S(504), S(38)));
            var text = Line(m.Message ?? "", Face(Theme.BodyFamily, 17), Theme.Text, new Rectangle(S(28), S(98), S(504), S(112)));
            var from = Line($"{Display.Source(m)}, {DateTimeOffset.FromUnixTimeSeconds(m.Time).LocalDateTime:t}",
                Face(Theme.BodyFamily, 13), Theme.Muted, new Rectangle(S(28), S(214), S(360), S(20)));
            more.Bounds = new Rectangle(S(390), S(214), S(142), S(20));
            more.Font = Face(Theme.BodyFamily, 13);
            more.ForeColor = Theme.Muted;
            var dismiss = new FlatButton { Text = "Dismiss", Primary = true, Font = Face(Theme.BodyFamily, 15), Bounds = new Rectangle(S(412), S(244), S(120), S(40)), TabStop = false };
            dismiss.Click += (_, _) => Dismissed?.Invoke();
            Controls.AddRange([bar, heading, subject, text, from, more, dismiss]);
            Extras(S(28), S(baseWidth - 56));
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
        var topic = Line(Display.Source(m), Face(Theme.BodyFamily, 12), Theme.Accent, new Rectangle(S(20), S(112), S(230), S(18)));
        var time = Line(DateTimeOffset.FromUnixTimeSeconds(m.Time).LocalDateTime.ToString("t") +
                (m.Priority >= 5 ? "  Urgent" : m.Priority == 4 ? "  High priority" : ""),
            Face(Theme.BodyFamily, 12), m.Priority >= 4 ? Theme.Urgent : Theme.Muted, new Rectangle(S(20), S(130), S(140), S(18)));

        var close = new FlatButton { Text = "✕", Font = Face(Theme.BodyFamily, 13), Bounds = new Rectangle(S(340), S(12), S(28), S(28)), TabStop = false };
        close.Click += (_, _) => Dismissed?.Invoke();
        Controls.AddRange([stripe, close, title, body, topic, time]);

        more.Bounds = new Rectangle(S(260), S(128), S(104), S(20));
        more.Font = Face(Theme.BodyFamily, 12);
        more.ForeColor = Theme.Muted;
        Controls.Add(more);

        Extras(S(20), S(baseWidth - 40));

        CloseOnClick(this, stripe, title, body, topic, time, more);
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

    static async void LoadPicture(PictureBox box, Task<byte[]?> loading)
    {
        var bytes = await loading;
        if (bytes is null || box.IsDisposed) return;
        try
        {
            using var stream = new MemoryStream(bytes);
            using var decoded = Image.FromStream(stream);
            var copy = new Bitmap(decoded); // Keeps no hold on the stream.
            box.Disposed += (_, _) => copy.Dispose();
            box.Image = copy;
        }
        catch (Exception e) when (e is ArgumentException or System.Runtime.InteropServices.ExternalException or OutOfMemoryException) { } // Not an image after all; the card stays without it.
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
