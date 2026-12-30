using NtfyTray.Core;

namespace NtfyTray;

/// <summary>Your own ntfy servers and the logins for them, one per server.</summary>
sealed class ServerDialog : Form
{
    const string Kept = "Saved. Type to replace it";

    readonly Settings settings;
    readonly ListBox list = new() { Dock = DockStyle.Fill, BorderStyle = BorderStyle.None, BackColor = Theme.Panel, ForeColor = Theme.Text, IntegralHeight = false };
    readonly Field address = new() { Dock = DockStyle.Fill };
    readonly Field user = new() { Dock = DockStyle.Fill };
    readonly Field secret = new() { Dock = DockStyle.Fill };
    readonly Label result = new() { Dock = DockStyle.Fill, ForeColor = Theme.Muted, UseMnemonic = false };
    string[] servers = [];

    /// <summary>True if anything was saved, so the connections need remaking.</summary>
    public bool Changed { get; private set; }

    public ServerDialog(Settings settings)
    {
        this.settings = settings;

        SuspendLayout();
        Text = "Servers and logins";
        Font = Theme.Body;
        BackColor = Theme.Ground;
        ForeColor = Theme.Text;
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(560, 460);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;

        var table = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Padding = new Padding(16) };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        void Row(Control control, int height)
        {
            table.RowStyles.Add(height > 0 ? new RowStyle(SizeType.Absolute, height) : new RowStyle(SizeType.Percent, 100));
            table.Controls.Add(control, 0, table.RowStyles.Count - 1);
        }

        Row(new Label { Dock = DockStyle.Fill, ForeColor = Theme.Muted, Text = "Add your own ntfy server, or sign in to one. Leave the username empty to use an access token." }, 44);
        Row(list, 0);
        address.Box.PlaceholderText = "Server address, such as ntfy.example.com";
        user.Box.PlaceholderText = "Username (optional)";
        secret.Box.UseSystemPasswordChar = true;
        Row(address, 40);
        Row(user, 40);
        Row(secret, 40);

        var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill };
        var save = new FlatButton { Text = "Save and check", Primary = true, Size = new Size(140, 30) };
        save.Click += async (_, _) => await SaveLogin();
        var use = new FlatButton { Text = "Use for new topics", Size = new Size(160, 30) };
        use.Click += (_, _) =>
        {
            if (list.SelectedIndex < 0) return;
            settings.Server = servers[list.SelectedIndex];
            Save();
        };
        var remove = new FlatButton { Text = "Remove login", Size = new Size(130, 30) };
        remove.Click += (_, _) =>
        {
            if (list.SelectedIndex < 0) return;
            var server = servers[list.SelectedIndex];
            settings.Logins.RemoveAll(l => l.Server == server);
            if (settings.Server == server) settings.Server = Servers.Default;
            Save();
        };
        buttons.Controls.AddRange([save, use, remove]);
        Row(buttons, 40);
        Row(result, 46);

        list.SelectedIndexChanged += (_, _) => ShowSelected();
        AcceptButton = save;
        Controls.Add(table);
        ResumeLayout();
        Fill(settings.Server);
    }

    void ShowSelected()
    {
        if (list.SelectedIndex < 0) return;
        var server = servers[list.SelectedIndex];
        var login = settings.LoginFor(server);
        address.Box.Text = server;
        user.Box.Text = login?.User ?? "";
        secret.Box.Clear();
        secret.Box.PlaceholderText = login is null ? "Password or access token" : Kept;
    }

    async Task SaveLogin()
    {
        result.ForeColor = Theme.Urgent;
        if (Servers.Normalize(address.Box.Text) is not { } server)
        {
            result.Text = "Enter a server address, such as ntfy.example.com";
            return;
        }
        var name = user.Box.Text.Trim();
        var existing = settings.LoginFor(server);
        var typed = secret.Box.Text;
        if (typed.Length == 0 && name.Length > 0 && existing is null)
        {
            result.Text = "Enter the password for that username.";
            return;
        }
        // An empty password box keeps the saved one.
        var stored = typed.Length > 0 ? Secret.Protect(typed) : existing?.ProtectedSecret;
        settings.Logins.RemoveAll(l => l.Server == server);
        var login = new ServerLogin { Server = server, User = name.Length > 0 ? name : null, ProtectedSecret = stored };
        settings.Logins.Add(login);
        Save(server);

        result.ForeColor = Theme.Muted;
        result.Text = "Checking…";
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        var error = await Servers.Check(http, server, login.Header());
        if (IsDisposed) return;
        var warning = server.StartsWith("http://") && stored is not null ? " This address is http, so the login is sent unencrypted." : "";
        result.ForeColor = error is null && warning.Length == 0 ? Theme.Accent : Theme.Urgent;
        result.Text = (error is null ? "Saved. The server answered." : $"Saved. {error}.") + warning;
    }

    void Save(string? select = null)
    {
        Changed = true;
        Store.Save("settings.json", settings);
        Fill(select ?? settings.Server);
    }

    void Fill(string select)
    {
        servers = settings.KnownServers();
        list.Items.Clear();
        foreach (var server in servers)
        {
            var login = settings.LoginFor(server);
            var how = login?.ProtectedSecret is null ? "no login" : login.User is { } u ? $"signed in as {u}" : "access token";
            list.Items.Add($"{Theme.Host(server)}   ({how}{(server == settings.Server ? ", new topics" : "")})");
        }
        list.SelectedIndex = Math.Max(0, Array.IndexOf(servers, select));
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Theme.Frame(this, Theme.Line);
    }
}
