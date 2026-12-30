using System.Diagnostics;
using NtfyTray.Core;

namespace NtfyTray;

/// <summary>Topics and settings on the left, message history on the right.</summary>
sealed class MainForm : Form
{
    readonly Settings settings;
    readonly Feed feed;

    readonly Field newTopic = new() { Dock = DockStyle.Fill };
    readonly TopicList topics = new() { Dock = DockStyle.Fill, BackColor = Theme.Panel };
    readonly MessageList messages = new() { Dock = DockStyle.Fill, BackColor = Theme.Ground };
    readonly Label empty = Caption("No messages yet. Add a topic on the left.");
    readonly Panel detail = new() { Dock = DockStyle.Bottom, Height = 200, BackColor = Theme.Panel, Padding = new Padding(16, 12, 16, 12), Visible = false };
    readonly Label detailTitle = new() { Dock = DockStyle.Top, Height = 28, Font = Theme.Strong, ForeColor = Theme.Text, UseMnemonic = false, AutoEllipsis = true };
    readonly TextBox detailText = new() { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, BorderStyle = BorderStyle.None, BackColor = Theme.Panel, ForeColor = Theme.Muted, ScrollBars = ScrollBars.Vertical };
    readonly FlowLayoutPanel buttonRow = new() { Dock = DockStyle.Bottom, Height = 38, WrapContents = false };
    readonly PictureBox preview = new() { Dock = DockStyle.Right, Width = 220, SizeMode = PictureBoxSizeMode.Zoom, Visible = false };
    string? previewing;
    readonly Label status = new() { AutoSize = true, ForeColor = Theme.Muted, Font = Theme.Small, Text = "Starting…", UseMnemonic = false };

    readonly ComboBox screenList = new()
    {
        DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat,
        BackColor = Theme.Raised, ForeColor = Theme.Text,
    };
    readonly ComboBox serverList = new()
    {
        DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat,
        BackColor = Theme.Raised, ForeColor = Theme.Text,
    };
    string[] servers = [];
    Screen[] screens = [];
    bool fillingScreens;

    public event Action? TopicsChanged;
    public event Action? HistoryCleared;
    public event Action? ScreenChanged;
    public event Action<int>? TestRequested;
    public event Action? WebhooksRequested;
    public event Action? SendRequested;
    public event Action<MessageButton>? ButtonPressed;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public Func<NtfyMessage, Task<byte[]?>>? Picture { get; set; }

    public MainForm(Settings settings, Feed feed)
    {
        this.settings = settings;
        this.feed = feed;

        SuspendLayout();
        Text = "ntfy-desktop";
        Font = Theme.Body;
        BackColor = Theme.Ground;
        ForeColor = Theme.Text;
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(980, 700);
        MinimumSize = new Size(760, 690);
        StartPosition = FormStartPosition.CenterScreen;
        using (var icon = Notifier.Draw(32, unread: false)) Icon = Icon.FromHandle(icon.GetHicon());

        Controls.Add(Content());
        Controls.Add(Sidebar());
        ResumeLayout();

        RefreshTopics();
        RefreshMessages();
    }

    Control Sidebar()
    {
        var side = new TableLayoutPanel { Dock = DockStyle.Left, Width = 264, BackColor = Theme.Panel, ColumnCount = 2, Padding = new Padding(14) };
        side.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        side.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 68));

        void Row(Control control, int height, int gap = 8)
        {
            var row = side.RowStyles.Count;
            side.RowStyles.Add(height > 0 ? new RowStyle(SizeType.Absolute, height + gap) : new RowStyle(SizeType.Percent, 100));
            control.Dock = DockStyle.Fill;
            control.Margin = new Padding(0, 0, 0, gap);
            side.Controls.Add(control, 0, row);
            side.SetColumnSpan(control, 2);
        }

        newTopic.Box.PlaceholderText = "Topic name";
        newTopic.Box.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Enter) return;
            e.SuppressKeyPress = true;
            AddTopic();
        };
        var add = new FlatButton { Text = "Add", Primary = true, Dock = DockStyle.Fill, Margin = new Padding(8, 0, 0, 8) };
        add.Click += (_, _) => AddTopic();

        side.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
        side.Controls.Add(Caption("Topics", Theme.Heading, Theme.Text), 0, 0);
        side.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        newTopic.Margin = new Padding(0, 0, 0, 8);
        side.Controls.Add(newTopic, 0, 1);
        side.Controls.Add(add, 1, 1);
        RefreshServers();
        Row(serverList, 28);

        topics.MuteToggled += _ => Store.Save("settings.json", settings);
        topics.KeyDown += (_, e) => { if (e.KeyCode == Keys.Delete) RemoveTopic(); };
        Row(topics, 0);
        var remove = new FlatButton { Text = "Remove selected topic" };
        remove.Click += (_, _) => RemoveTopic();
        Row(remove, 30, 18);

        var sticky = new Toggle { Text = "Popups stay until clicked", Checked = settings.StickyPopups };
        screenList.Enabled = sticky.Checked;
        RefreshScreens();
        screenList.SelectedIndexChanged += (_, _) =>
        {
            if (fillingScreens) return;
            settings.PopupScreen = screenList.SelectedIndex > 0 ? screens[screenList.SelectedIndex - 1].DeviceName : null;
            Store.Save("settings.json", settings);
            ScreenChanged?.Invoke();
        };
        sticky.CheckedChanged += (_, _) =>
        {
            settings.StickyPopups = screenList.Enabled = sticky.Checked;
            Store.Save("settings.json", settings);
        };
        Row(sticky, 28);
        Row(screenList, 28);

        var startup = new Toggle { Text = "Start with Windows", Checked = Store.StartsAtLogin, Enabled = Store.Override is null };
        startup.CheckedChanged += (_, _) => Store.StartsAtLogin = startup.Checked;
        Row(startup, 28);

        var update = new Toggle { Text = "Update automatically", Checked = settings.AutoUpdate };
        update.CheckedChanged += (_, _) =>
        {
            settings.AutoUpdate = update.Checked;
            Store.Save("settings.json", settings);
        };
        Row(update, 28);

        var logins = new FlatButton { Text = "Servers and logins…" };
        logins.Click += (_, _) => EditServers();
        Row(logins, 30);

        var hooks = new FlatButton { Text = "Webhooks…" };
        hooks.Click += (_, _) => WebhooksRequested?.Invoke();
        Row(hooks, 30);

        var tests = new TableLayoutPanel { ColumnCount = 2 };
        tests.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        tests.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        var test = new FlatButton { Text = "Test popup", Dock = DockStyle.Fill, Margin = new Padding(0, 0, 4, 0) };
        test.Click += (_, _) => TestRequested?.Invoke(3);
        var alarm = new FlatButton { Text = "Test alarm", Dock = DockStyle.Fill, Margin = new Padding(4, 0, 0, 0) };
        alarm.Click += (_, _) => TestRequested?.Invoke(5);
        tests.Controls.Add(test, 0, 0);
        tests.Controls.Add(alarm, 1, 0);
        Row(tests, 32, 0);
        return side;
    }

    Control Content()
    {
        var content = new Panel { Dock = DockStyle.Fill, Padding = new Padding(16, 14, 12, 12) };

        var header = new TableLayoutPanel { Dock = DockStyle.Top, Height = 58, ColumnCount = 3, RowCount = 2 };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 136));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 116));
        var heading = Caption("Messages", Theme.Heading, Theme.Text);
        heading.Margin = status.Margin = new Padding(0);
        var clear = new FlatButton { Text = "Clear history", Dock = DockStyle.Top, Height = 30, Margin = new Padding(0) };
        clear.Click += (_, _) =>
        {
            feed.Clear();
            RefreshMessages();
            HistoryCleared?.Invoke();
        };
        header.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
        header.RowStyles.Add(new RowStyle(SizeType.Absolute, 22));
        header.Controls.Add(heading, 0, 0);
        header.Controls.Add(status, 0, 1);
        var send = new FlatButton { Text = "Send message…", Primary = true, Dock = DockStyle.Top, Height = 30, Margin = new Padding(0, 0, 8, 0) };
        send.Click += (_, _) => SendRequested?.Invoke();
        header.Controls.Add(send, 1, 0);
        header.Controls.Add(clear, 2, 0);

        detail.Controls.Add(detailText);
        detail.Controls.Add(preview);
        detail.Controls.Add(detailTitle);
        detail.Controls.Add(buttonRow);

        empty.Dock = DockStyle.Fill;
        empty.TextAlign = ContentAlignment.MiddleCenter;
        messages.SelectedIndexChanged += (_, _) => ShowDetail();
        messages.DoubleClick += (_, _) => OpenSelected();

        content.Controls.Add(messages);
        content.Controls.Add(empty);
        content.Controls.Add(detail);
        content.Controls.Add(header);
        return content;
    }

    /// <summary>Lists the monitors that are plugged in now.</summary>
    public void RefreshScreens()
    {
        fillingScreens = true;
        screens = Screen.AllScreens;
        screenList.Items.Clear();
        screenList.Items.Add("On the main screen");
        for (var i = 0; i < screens.Length; i++)
        {
            screenList.Items.Add($"On screen {i + 1} ({screens[i].Bounds.Width}×{screens[i].Bounds.Height})");
        }
        screenList.SelectedIndex = Array.FindIndex(screens, s => s.DeviceName == settings.PopupScreen) + 1;
        fillingScreens = false;
    }

    void RefreshServers(string? select = null)
    {
        servers = settings.KnownServers();
        serverList.Items.Clear();
        foreach (var server in servers) serverList.Items.Add($"On {Theme.Host(server)}");
        serverList.SelectedIndex = Math.Max(0, Array.IndexOf(servers, select ?? settings.Server));
    }

    void EditServers()
    {
        using var dialog = new ServerDialog(settings);
        dialog.ShowDialog(this);
        RefreshServers();
        if (dialog.Changed) Changed();
    }

    static Label Caption(string text, Font? font = null, Color? color = null) => new()
    {
        Text = text, Font = font ?? Theme.Small, ForeColor = color ?? Theme.Muted,
        AutoSize = false, Dock = DockStyle.Fill, Margin = new Padding(0),
    };

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Theme.Frame(this, Theme.Line);
    }

    public void SetStatus(string text) =>
        status.Text = !settings.StickyPopups && Notifier.BlockedByWindows
            ? $"{text}. Notifications are turned off in Windows Settings"
            : text;

    public void RefreshMessages()
    {
        var selected = Selected?.Id;
        messages.BeginUpdate();
        messages.Items.Clear();
        foreach (var m in feed.Messages) messages.Items.Add(m);
        messages.SelectedItem = feed.Messages.FirstOrDefault(m => m.Id == selected);
        messages.EndUpdate();
        messages.Visible = feed.Messages.Count > 0;
        empty.Visible = feed.Messages.Count == 0;
        ShowDetail();
    }

    void RefreshTopics()
    {
        topics.Items.Clear();
        foreach (var topic in settings.Topics) topics.Items.Add(topic);
    }

    void AddTopic()
    {
        var name = newTopic.Box.Text.Trim();
        if (!Feed.IsValidTopic(name))
        {
            MessageBox.Show(this, "Topic names use 1 to 64 letters, numbers, - or _.", "ntfy-desktop");
            return;
        }
        var server = servers[serverList.SelectedIndex];
        if (!settings.Topics.Any(t => t.Name == name && t.Server == server))
        {
            settings.Topics.Add(new Topic { Name = name, Server = server, IsNew = true });
            RefreshTopics();
            Changed();
        }
        newTopic.Box.Clear();
    }

    void RemoveTopic()
    {
        if (topics.SelectedItem is not Topic topic) return;
        settings.Topics.Remove(topic);
        RefreshTopics();
        Changed();
    }

    void Changed()
    {
        Store.Save("settings.json", settings);
        TopicsChanged?.Invoke();
    }

    NtfyMessage? Selected => messages.SelectedItem as NtfyMessage;

    static string? Link(NtfyMessage? m) =>
        new[] { m?.Click }
            .Concat(m?.Actions?.Where(a => a.Action == "view").Select(a => a.Url) ?? [])
            .Append(m?.Attachment?.Url)
            .FirstOrDefault(Display.IsWebLink);

    void ShowDetail()
    {
        var m = Selected;
        detail.Visible = m is not null;
        if (m is null) return;
        ShowButtons(m);
        ShowPicture(m);
        detailTitle.Text = Display.Title(m);
        string?[] lines =
        [
            m.Message,
            Display.PlainTags(m) is { Length: > 0 } tags ? $"Tags: {tags}" : null,
            Link(m) is { } link ? $"Link: {link}" : null,
        ];
        detailText.Text = string.Join("\n\n", lines.Where(l => !string.IsNullOrEmpty(l))).ReplaceLineEndings("\r\n");
    }

    void ShowButtons(NtfyMessage m)
    {
        foreach (var old in buttonRow.Controls.Cast<Control>().ToArray()) old.Dispose();
        foreach (var button in Buttons.For(m))
        {
            var control = new FlatButton
            {
                Text = button.Label, Primary = buttonRow.Controls.Count == 0, Margin = new Padding(0, LogicalToDeviceUnits(6), LogicalToDeviceUnits(8), 0),
                Size = LogicalToDeviceUnits(new Size(124, 32)),
            };
            control.Click += (_, _) => ButtonPressed?.Invoke(button);
            buttonRow.Controls.Add(control);
        }
    }

    async void ShowPicture(NtfyMessage m)
    {
        if (previewing == m.Id) return;
        previewing = m.Id;
        preview.Visible = false;
        preview.Image?.Dispose();
        preview.Image = null;
        if (!Pictures.CanPreview(m) || Picture is null) return;
        var bytes = await Picture(m);
        if (bytes is null || previewing != m.Id || IsDisposed) return;
        try
        {
            using var stream = new MemoryStream(bytes);
            using var decoded = Image.FromStream(stream);
            preview.Image = new Bitmap(decoded);
            preview.Visible = true;
        }
        catch (Exception e) when (e is ArgumentException or System.Runtime.InteropServices.ExternalException or OutOfMemoryException) { } // Not an image after all.
    }

    void OpenSelected()
    {
        if (Link(Selected) is { } url) Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        // Closing the window keeps the app running in the tray.
        if (e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            Hide();
        }
        base.OnFormClosing(e);
    }
}
