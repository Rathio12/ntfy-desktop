using NtfyTray.Core;

namespace NtfyTray;

/// <summary>Add and remove webhooks, and check that they receive.</summary>
sealed class WebhookDialog : Form
{
    static readonly (string Label, int Priority)[] Levels =
        [("All priorities", 1), ("Priority 3 and up", 3), ("Priority 4 and up", 4), ("Priority 5 only", 5)];

    readonly Settings settings;
    readonly Forwarder forwarder;
    readonly ListBox list = new() { Dock = DockStyle.Fill, BorderStyle = BorderStyle.None, BackColor = Theme.Panel, ForeColor = Theme.Text, IntegralHeight = false };
    readonly Field address = new() { Dock = DockStyle.Fill };
    readonly ComboBox level = new() { DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat, BackColor = Theme.Raised, ForeColor = Theme.Text, Dock = DockStyle.Fill };
    readonly Label result = new() { Dock = DockStyle.Fill, ForeColor = Theme.Muted, UseMnemonic = false };

    public WebhookDialog(Settings settings, Forwarder forwarder)
    {
        this.settings = settings;
        this.forwarder = forwarder;

        SuspendLayout();
        Text = "Webhooks";
        Font = Theme.Body;
        BackColor = Theme.Ground;
        ForeColor = Theme.Text;
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(560, 380);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;

        var table = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Padding = new Padding(16) };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 170));
        foreach (var height in new float[] { 44, 40, 40, 0, 40, 46 })
        {
            table.RowStyles.Add(height > 0 ? new RowStyle(SizeType.Absolute, height) : new RowStyle(SizeType.Percent, 100));
        }

        var help = new Label { Dock = DockStyle.Fill, ForeColor = Theme.Muted, Text = "Alerts are also posted to these addresses: Discord, Slack, Teams or your own server." };
        table.Controls.Add(help, 0, 0);
        table.SetColumnSpan(help, 2);

        address.Box.PlaceholderText = "https://…";
        address.Box.UseSystemPasswordChar = true;
        table.Controls.Add(address, 0, 1);
        table.SetColumnSpan(address, 2);

        foreach (var (label, _) in Levels) level.Items.Add(label);
        level.SelectedIndex = 0;
        var add = new FlatButton { Text = "Add and send test", Primary = true, Dock = DockStyle.Fill };
        add.Click += async (_, _) => await Add();
        table.Controls.Add(level, 0, 2);
        table.Controls.Add(add, 1, 2);

        table.Controls.Add(list, 0, 3);
        table.SetColumnSpan(list, 2);

        var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill };
        var test = new FlatButton { Text = "Send test", Size = new Size(110, 30) };
        test.Click += async (_, _) =>
        {
            if (list.SelectedIndex >= 0) await Test(settings.Webhooks[list.SelectedIndex]);
            else result.Text = "Select a webhook first.";
        };
        var remove = new FlatButton { Text = "Remove", Size = new Size(110, 30) };
        remove.Click += (_, _) =>
        {
            if (list.SelectedIndex < 0) return;
            settings.Webhooks.RemoveAt(list.SelectedIndex);
            Save();
        };
        buttons.Controls.AddRange([test, remove]);
        table.Controls.Add(buttons, 0, 4);
        table.SetColumnSpan(buttons, 2);
        table.Controls.Add(result, 0, 5);
        table.SetColumnSpan(result, 2);

        Controls.Add(table);
        ResumeLayout();
        Fill();
    }

    async Task Add()
    {
        var url = address.Box.Text.Trim();
        if (!Display.IsWebLink(url))
        {
            result.Text = "Enter a web address that starts with https://";
            return;
        }
        var hook = new WebhookSetting { MinPriority = Levels[level.SelectedIndex].Priority };
        hook.SetUrl(url);
        settings.Webhooks.Add(hook);
        address.Box.Clear();
        Save();
        await Test(hook);
    }

    async Task Test(WebhookSetting hook)
    {
        if (hook.GetUrl() is not { } url) return;
        result.ForeColor = Theme.Muted;
        result.Text = "Sending test alert…";
        var error = await forwarder.Send(url, Forwarder.TestAlert(3));
        if (IsDisposed) return;
        result.ForeColor = error is null ? Theme.Accent : Theme.Urgent;
        result.Text = error is null ? "Test alert delivered." : $"Not delivered. {error}.";
    }

    void Save()
    {
        Store.Save("settings.json", settings);
        Fill();
    }

    void Fill()
    {
        list.Items.Clear();
        foreach (var hook in settings.Webhooks) list.Items.Add(Forwarder.Describe(hook.GetUrl() ?? "", hook.MinPriority));
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Theme.Frame(this, Theme.Line);
    }
}
