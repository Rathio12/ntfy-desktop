using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace NtfyTray;

/// <summary>Colours, fonts and the few custom controls of the dark design.</summary>
static class Theme
{
    /// <summary>A server address without its https://, for showing.</summary>
    public static string Host(string server) => server.StartsWith("https://") ? server[8..] : server;

    public static readonly Color Ground = Color.FromArgb(22, 28, 30);
    public static readonly Color Panel = Color.FromArgb(29, 37, 39);
    public static readonly Color Raised = Color.FromArgb(39, 49, 52);
    public static readonly Color Line = Color.FromArgb(53, 66, 70);
    public static readonly Color Text = Color.FromArgb(232, 239, 238);
    public static readonly Color Muted = Color.FromArgb(146, 164, 166);
    public static readonly Color Accent = Color.FromArgb(78, 190, 166);
    public static readonly Color Urgent = Color.FromArgb(244, 118, 99);

    public const string BodyFamily = "Segoe UI Variable Text";
    public const string HeadingFamily = "Segoe UI Variable Display Semib";

    public static readonly Font Body = new(BodyFamily, 9.75f);
    public static readonly Font Small = new(BodyFamily, 8.5f);
    public static readonly Font Strong = new("Segoe UI Variable Text Semibold", 10f);
    public static readonly Font Heading = new(HeadingFamily, 14f);

    public static Color PriorityColor(int priority) => priority >= 4 ? Urgent : priority <= 2 ? Line : Accent;

    public static GraphicsPath Rounded(Rectangle r, int radius)
    {
        var d = Math.Max(1, radius * 2);
        var path = new GraphicsPath();
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    public static void Fill(Graphics g, Color color, Rectangle r, int radius)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var brush = new SolidBrush(color);
        using var path = Rounded(r, radius);
        g.FillPath(brush, path);
    }

    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

    /// <summary>Windows 11 rounded corners and a matching frame; ignored by older Windows.</summary>
    public static void Frame(Form form, Color border)
    {
        const int DarkTitle = 20, Corners = 33, BorderColor = 34, CaptionColor = 35;
        Set(DarkTitle, 1);
        Set(Corners, 2);
        Set(BorderColor, ColorTranslator.ToWin32(border));
        Set(CaptionColor, ColorTranslator.ToWin32(Ground));

        void Set(int attribute, int value) => _ = DwmSetWindowAttribute(form.Handle, attribute, ref value, sizeof(int));
    }
}

/// <summary>A flat rounded button: filled for the main action, quiet otherwise.</summary>
sealed class FlatButton : Button
{
    bool hover;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Primary { get; init; }

    public FlatButton()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        // Stops the built-in dark mode from painting over OnPaint.
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        Cursor = Cursors.Hand;
        Font = Theme.Body;
    }

    protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? Theme.Ground);
        var fill = Primary ? Theme.Accent : hover ? Theme.Line : Theme.Raised;
        if (Primary && hover) fill = ControlPaint.Light(Theme.Accent, 0.2f);
        var area = new Rectangle(0, 0, Width - 1, Height - 1);
        Theme.Fill(g, fill, area, LogicalToDeviceUnits(6));
        var color = !Enabled ? Theme.Muted : Primary ? Theme.Ground : Theme.Text;
        TextRenderer.DrawText(g, Text, Font, area, color,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g, Rectangle.Inflate(area, -3, -3), Theme.Text, fill);
    }
}

/// <summary>An on/off switch with its label.</summary>
sealed class Toggle : CheckBox
{
    public Toggle()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        AutoSize = false;
        Cursor = Cursors.Hand;
        Font = Theme.Body;
    }

    public static void DrawSwitch(Graphics g, Rectangle r, bool on, bool enabled = true)
    {
        var track = on && enabled ? Theme.Accent : Theme.Line;
        Theme.Fill(g, track, r, r.Height / 2);
        var knob = r.Height - 6;
        using var brush = new SolidBrush(on && enabled ? Theme.Ground : Theme.Muted);
        g.FillEllipse(brush, on ? r.Right - knob - 3 : r.X + 3, r.Y + 3, knob, knob);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? Theme.Ground);
        int width = LogicalToDeviceUnits(34), height = LogicalToDeviceUnits(18);
        var track = new Rectangle(Width - width - 1, (Height - height) / 2, width, height);
        DrawSwitch(g, track, Checked, Enabled);
        TextRenderer.DrawText(g, Text, Font, new Rectangle(0, 0, track.X - 4, Height), Enabled ? Theme.Text : Theme.Muted,
            TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g, ClientRectangle, Theme.Text, BackColor);
    }
}

/// <summary>A text box inside a rounded field.</summary>
sealed class Field : Panel
{
    public TextBox Box { get; } = new() { BorderStyle = BorderStyle.None, BackColor = Theme.Raised, ForeColor = Theme.Text, Font = Theme.Body };

    public Field()
    {
        DoubleBuffered = true;
        ResizeRedraw = true;
        Controls.Add(Box);
        Box.GotFocus += (_, _) => Invalidate();
        Box.LostFocus += (_, _) => Invalidate();
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        var pad = LogicalToDeviceUnits(9);
        Box.SetBounds(pad, (Height - Box.PreferredHeight) / 2, Width - pad * 2, Box.PreferredHeight);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var area = new Rectangle(0, 0, Width - 1, Height - 1);
        Theme.Fill(e.Graphics, Theme.Raised, area, LogicalToDeviceUnits(6));
        if (!Box.Focused) return;
        using var pen = new Pen(Theme.Accent);
        using var path = Theme.Rounded(area, LogicalToDeviceUnits(6));
        e.Graphics.DrawPath(pen, path);
    }
}
