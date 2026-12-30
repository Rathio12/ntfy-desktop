using Avalonia;
using Avalonia.Controls;
using NtfyTray.Core;

namespace NtfyDesktop.Mac;

/// <summary>Your own ntfy servers and the logins for them, one per server.</summary>
sealed class ServerWindow : Window
{
    readonly Settings settings;
    readonly ListBox list = new() { Height = 150 };
    readonly TextBox address = new() { PlaceholderText = "Server address, such as ntfy.example.com" };
    readonly TextBox user = new() { PlaceholderText = "Username (empty for an access token)" };
    readonly TextBox secret = new() { PasswordChar = '•', PlaceholderText = "Password or access token" };
    readonly TextBlock result = Ui.Label("", 13, Ui.Muted);
    string[] servers = [];

    /// <summary>True if anything was saved, so the connections need remaking.</summary>
    public bool Changed { get; private set; }

    public ServerWindow(Settings settings)
    {
        this.settings = settings;
        Title = "Servers and logins";
        Width = 520;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        Background = Ui.Ground;
        result.TextWrapping = Avalonia.Media.TextWrapping.Wrap;

        list.SelectionChanged += (_, _) =>
        {
            if (list.SelectedIndex < 0) return;
            var login = settings.LoginFor(servers[list.SelectedIndex]);
            address.Text = servers[list.SelectedIndex];
            user.Text = login?.User ?? "";
            secret.Text = "";
            secret.PlaceholderText = login?.Secret is null ? "Password or access token" : "Saved. Type to replace it";
        };
        var buttons = new StackPanel
        {
            Orientation = Avalonia.Layout.Orientation.Horizontal,
            Spacing = 8,
            Children =
            {
                Ui.Button("Save and check", SaveLogin),
                Ui.Button("Use for new topics", () =>
                {
                    if (list.SelectedIndex < 0) return;
                    settings.Server = servers[list.SelectedIndex];
                    Save(settings.Server);
                }),
                Ui.Button("Remove login", () =>
                {
                    if (list.SelectedIndex < 0) return;
                    var server = servers[list.SelectedIndex];
                    settings.Logins.RemoveAll(l => l.Server == server);
                    if (settings.Server == server) settings.Server = Servers.Default;
                    Save(settings.Server);
                }),
            },
        };
        var help = Ui.Label("Add your own ntfy server, or sign in to one.", 13, Ui.Muted);
        Content = new StackPanel { Margin = new Thickness(16), Spacing = 10, Children = { help, list, address, user, secret, buttons, result } };
        Fill(settings.Server);
    }

    async void SaveLogin()
    {
        result.Foreground = Ui.Urgent;
        if (Servers.Normalize(address.Text) is not { } server)
        {
            result.Text = "Enter a server address, such as ntfy.example.com";
            return;
        }
        var name = user.Text?.Trim() ?? "";
        var existing = settings.LoginFor(server);
        var typed = secret.Text ?? "";
        if (typed.Length == 0 && name.Length > 0 && existing is null)
        {
            result.Text = "Enter the password for that username.";
            return;
        }
        var login = new ServerLogin
        {
            Server = server,
            User = name.Length > 0 ? name : null,
            Secret = typed.Length > 0 ? typed : existing?.Secret,
        };
        settings.Logins.RemoveAll(l => l.Server == server);
        settings.Logins.Add(login);
        Save(server);

        result.Foreground = Ui.Muted;
        result.Text = "Checking…";
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        var error = await Servers.Check(http, server, login.Header());
        var warning = server.StartsWith("http://") && login.Secret is not null ? " This address is http, so the login is sent unencrypted." : "";
        result.Foreground = error is null && warning.Length == 0 ? Ui.Accent : Ui.Urgent;
        result.Text = (error is null ? "Saved. The server answered." : $"Saved. {error}.") + warning;
    }

    void Save(string select)
    {
        Changed = true;
        MacStore.Save("settings.json", settings);
        Fill(select);
    }

    void Fill(string select)
    {
        servers = settings.KnownServers();
        list.ItemsSource = servers.Select(server =>
        {
            var login = settings.LoginFor(server);
            var how = login?.Secret is null ? "no login" : login.User is { } u ? $"signed in as {u}" : "access token";
            return $"{Ui.Host(server)}   ({how}{(server == settings.Server ? ", new topics" : "")})";
        }).ToList();
        list.SelectedIndex = Math.Max(0, Array.IndexOf(servers, select));
    }
}
