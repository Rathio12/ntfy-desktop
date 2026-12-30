using NtfyTray.Core;

namespace NtfyTray;

/// <summary>Base for the two owner-drawn lists.</summary>
abstract class DarkList : ListBox
{
    protected DarkList()
    {
        DrawMode = DrawMode.OwnerDrawFixed;
        BorderStyle = BorderStyle.None;
        IntegralHeight = false;
        ForeColor = Theme.Text;
        Font = Theme.Body;
    }

    protected abstract int LogicalRowHeight { get; }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        ItemHeight = LogicalToDeviceUnits(LogicalRowHeight);
    }

    protected override void OnDpiChangedAfterParent(EventArgs e)
    {
        base.OnDpiChangedAfterParent(e);
        ItemHeight = LogicalToDeviceUnits(LogicalRowHeight);
    }

    protected override void OnDrawItem(DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= Items.Count) return;
        // Drawn off screen first so rows do not flicker.
        using var buffer = BufferedGraphicsManager.Current.Allocate(e.Graphics, e.Bounds);
        var g = buffer.Graphics;
        using (var back = new SolidBrush(BackColor)) g.FillRectangle(back, e.Bounds);
        DrawRow(g, Items[e.Index], e.Bounds, (e.State & DrawItemState.Selected) != 0);
        buffer.Render();
    }

    protected abstract void DrawRow(Graphics g, object item, Rectangle bounds, bool selected);

    protected void DrawText(Graphics g, string text, Font font, Rectangle area, Color color,
        TextFormatFlags extra = TextFormatFlags.Default) =>
        TextRenderer.DrawText(g, text, font, area, color,
            extra | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine |
            TextFormatFlags.VerticalCenter | TextFormatFlags.PreserveGraphicsTranslateTransform);
}

sealed class MessageList : DarkList
{
    protected override int LogicalRowHeight => 72;

    protected override void DrawRow(Graphics g, object item, Rectangle bounds, bool selected)
    {
        var m = (NtfyMessage)item;
        int S(int value) => LogicalToDeviceUnits(value);
        var card = new Rectangle(bounds.X, bounds.Y + S(3), bounds.Width - S(4), bounds.Height - S(6));
        var fill = selected ? Theme.Raised : Theme.Panel;
        Theme.Fill(g, fill, card, S(8));
        Theme.Fill(g, Theme.PriorityColor(m.Priority), new Rectangle(card.X + S(8), card.Y + S(10), S(4), card.Height - S(20)), S(2));

        var time = DateTimeOffset.FromUnixTimeSeconds(m.Time).LocalDateTime;
        var when = time.Date == DateTime.Today ? time.ToString("t") : time.ToString("d");
        var side = S(150);
        var left = card.X + S(22);
        var width = card.Width - S(22) - side - S(20);
        var right = card.Right - side - S(14);

        DrawText(g, Display.Title(m), Theme.Strong, new Rectangle(left, card.Y + S(8), width, S(24)), Theme.Text);
        DrawText(g, (m.Message ?? "").ReplaceLineEndings(" "), Theme.Body, new Rectangle(left, card.Y + S(34), width, S(22)), Theme.Muted);
        DrawText(g, when, Theme.Small, new Rectangle(right, card.Y + S(8), side, S(24)), Theme.Muted, TextFormatFlags.Right);
        DrawText(g, m.Topic, Theme.Small, new Rectangle(right, card.Y + S(34), side, S(22)), Theme.Accent, TextFormatFlags.Right);
    }
}

/// <summary>Topics, each with a switch for its popups.</summary>
sealed class TopicList : DarkList
{
    public event Action<Topic>? MuteToggled;

    protected override int LogicalRowHeight => 42;

    Rectangle Switch(Rectangle row) => new(
        row.Right - LogicalToDeviceUnits(42), row.Y + (row.Height - LogicalToDeviceUnits(18)) / 2,
        LogicalToDeviceUnits(34), LogicalToDeviceUnits(18));

    protected override void DrawRow(Graphics g, object item, Rectangle bounds, bool selected)
    {
        var topic = (Topic)item;
        if (selected) Theme.Fill(g, Theme.Raised, Rectangle.Inflate(bounds, 0, -LogicalToDeviceUnits(2)), LogicalToDeviceUnits(6));
        var name = new Rectangle(bounds.X + LogicalToDeviceUnits(8), bounds.Y, bounds.Width - LogicalToDeviceUnits(58), bounds.Height);
        var color = topic.Muted ? Theme.Muted : Theme.Text;
        if (topic.Server is null or Servers.Default) DrawText(g, topic.Name, Theme.Body, name, color);
        else
        {
            var half = name.Height / 2;
            DrawText(g, topic.Name, Theme.Body, new Rectangle(name.X, name.Y + LogicalToDeviceUnits(2), name.Width, half), color);
            DrawText(g, Theme.Host(topic.Server), Theme.Small, new Rectangle(name.X, name.Y + half, name.Width, half - LogicalToDeviceUnits(2)), Theme.Muted);
        }
        Toggle.DrawSwitch(g, Switch(bounds), !topic.Muted);
    }

    void Flip(int index)
    {
        var topic = (Topic)Items[index];
        topic.Muted = !topic.Muted;
        Invalidate(GetItemRectangle(index));
        MuteToggled?.Invoke(topic);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        var index = IndexFromPoint(e.Location);
        if (e.Button == MouseButtons.Left && index >= 0 && Switch(GetItemRectangle(index)).Contains(e.Location)) Flip(index);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyCode != Keys.Space || SelectedIndex < 0) return;
        e.SuppressKeyPress = true;
        Flip(SelectedIndex);
    }
}
