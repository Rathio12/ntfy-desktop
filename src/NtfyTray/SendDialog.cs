using NtfyTray.Core;

namespace NtfyTray;

/// <summary>Write a message and publish it to one of your topics.</summary>
sealed class SendDialog : Form
{
    static readonly string[] Priorities = ["1 min", "2 low", "3 default", "4 high", "5 urgent"];

    readonly ComboBox to = new() { DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat, BackColor = Theme.Raised, ForeColor = Theme.Text, Dock = DockStyle.Fill };
    readonly ComboBox priority = new() { DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat, BackColor = Theme.Raised, ForeColor = Theme.Text, Dock = DockStyle.Fill };
    readonly Field title = new() { Dock = DockStyle.Fill };
    readonly TextBox message = new() { Dock = DockStyle.Fill, Multiline = true, PlaceholderText = "Message", BorderStyle = BorderStyle.None, BackColor = Theme.Raised, ForeColor = Theme.Text, ScrollBars = ScrollBars.Vertical };
    readonly Field tags = new() { Dock = DockStyle.Fill };
    readonly Field link = new() { Dock = DockStyle.Fill };
    readonly Label result = new() { Dock = DockStyle.Fill, ForeColor = Theme.Muted, UseMnemonic = false };

    public SendDialog(Settings settings, HttpClient http)
    {
        SuspendLayout();
        Text = "Send message";
        Font = Theme.Body;
        BackColor = Theme.Ground;
        ForeColor = Theme.Text;
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(520, 440);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;

        var topics = settings.Topics.ToArray();
        foreach (var topic in topics) to.Items.Add($"{topic.Name}  on {Theme.Host(topic.Server ?? settings.Server)}");
        if (topics.Length > 0) to.SelectedIndex = 0;
        priority.Items.AddRange(Priorities);
        priority.SelectedIndex = 2;
        title.Box.PlaceholderText = "Title (optional)";
        tags.Box.PlaceholderText = "Tags, such as warning, disk (optional)";
        link.Box.PlaceholderText = "Link to open (optional)";

        var table = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Padding = new Padding(16) };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        foreach (var (control, height) in new (Control, int)[]
        {
            (to, 36), (title, 40), (message, 0), (priority, 36), (tags, 40), (link, 40),
        })
        {
            table.RowStyles.Add(height > 0 ? new RowStyle(SizeType.Absolute, height) : new RowStyle(SizeType.Percent, 100));
            table.Controls.Add(control, 0, table.RowStyles.Count - 1);
        }

        var send = new FlatButton { Text = "Send", Primary = true, Dock = DockStyle.Right, Width = 110 };
        var bottom = new Panel { Dock = DockStyle.Fill };
        bottom.Controls.Add(result);
        bottom.Controls.Add(send);
        table.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
        table.Controls.Add(bottom, 0, table.RowStyles.Count - 1);

        send.Click += async (_, _) =>
        {
            result.ForeColor = Theme.Urgent;
            if (to.SelectedIndex < 0) { result.Text = "Add a topic first."; return; }
            if (message.Text.Trim().Length == 0) { result.Text = "Write a message first."; return; }
            var topic = topics[to.SelectedIndex];
            var server = topic.Server ?? settings.Server;
            send.Enabled = false;
            result.ForeColor = Theme.Muted;
            result.Text = "Sending…";
            var error = await Publisher.Send(http, server, settings.LoginFor(server)?.Header(),
                new Draft(topic.Name, message.Text.ReplaceLineEndings("\n"), title.Box.Text, priority.SelectedIndex + 1, tags.Box.Text, link.Box.Text));
            if (IsDisposed) return;
            send.Enabled = true;
            result.ForeColor = error is null ? Theme.Accent : Theme.Urgent;
            result.Text = error is null ? "Sent." : $"Not sent. {error}.";
            if (error is null) message.Clear();
        };

        Controls.Add(table);
        ResumeLayout();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Theme.Frame(this, Theme.Line);
    }
}
