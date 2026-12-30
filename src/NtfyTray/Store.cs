using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Win32;
using NtfyTray.Core;

namespace NtfyTray;

sealed class Settings
{
    /// <summary>The server new topics are added to.</summary>
    public string Server { get; set; } = Servers.Default;
    public List<ServerLogin> Logins { get; set; } = [];
    public List<Topic> Topics { get; set; } = [];
    /// <summary>Own popups that stay until clicked, instead of Windows notifications.</summary>
    public bool StickyPopups { get; set; } = true;
    /// <summary>Device name of the screen for those popups; null means the main screen.</summary>
    public string? PopupScreen { get; set; }
    public bool AutoUpdate { get; set; } = true;
    /// <summary>The single access token of earlier versions; moved into Logins on start.</summary>
    public string? ProtectedToken { get; set; }

    public List<WebhookSetting> Webhooks { get; set; } = [];

    public ServerLogin? LoginFor(string server) => Logins.FirstOrDefault(l => l.Server == server);

    public IReadOnlyList<Subscription> Subscriptions() => Topics
        .GroupBy(t => t.Server ?? Server)
        .Select(g => new Subscription(g.Key, g.Select(t => t.Name).ToArray(), LoginFor(g.Key)?.Header()))
        .ToList();

    public string[] KnownServers() => new[] { Server, Servers.Default }
        .Concat(Logins.Select(l => l.Server))
        .Concat(Topics.Select(t => t.Server ?? Server))
        .Distinct().ToArray();

    /// <summary>Brings settings saved by an earlier version up to date.</summary>
    public bool Upgrade()
    {
        var server = Servers.Normalize(Server) ?? Servers.Default;
        var changed = server != Server;
        Server = server;
        changed |= Topic.Adopt(Topics, Server);
        if (ProtectedToken is null) return changed;
        if (LoginFor(Server) is null) Logins.Add(new ServerLogin { Server = Server, ProtectedSecret = ProtectedToken });
        ProtectedToken = null;
        return true;
    }
}

sealed class ServerLogin
{
    public string Server { get; set; } = "";
    /// <summary>Empty when the secret is an access token.</summary>
    public string? User { get; set; }
    /// <summary>Password or token, encrypted for the current Windows user.</summary>
    public string? ProtectedSecret { get; set; }

    public AuthenticationHeaderValue? Header() => Servers.Login(User, Secret.Read(ProtectedSecret));
}

sealed class WebhookSetting
{
    /// <summary>A webhook address is a password in itself, so it is stored encrypted.</summary>
    public string? ProtectedUrl { get; set; }
    public int MinPriority { get; set; } = 1;

    public string? GetUrl() => Secret.Read(ProtectedUrl);
    public void SetUrl(string url) => ProtectedUrl = Secret.Protect(url);
}

/// <summary>Encryption only the current Windows user can undo.</summary>
static class Secret
{
    public static string? Read(string? stored)
    {
        if (string.IsNullOrEmpty(stored)) return null;
        try
        {
            var bytes = ProtectedData.Unprotect(Convert.FromBase64String(stored), null, DataProtectionScope.CurrentUser);
            return Encoding.UTF8.GetString(bytes);
        }
        catch (Exception e) when (e is CryptographicException or FormatException) { return null; }
    }

    public static string? Protect(string value) =>
        value.Length == 0 ? null : Convert.ToBase64String(ProtectedData.Protect(
            Encoding.UTF8.GetBytes(value), null, DataProtectionScope.CurrentUser));
}

/// <summary>Settings and history on disk, and the start-at-login registry entry.</summary>
static class Store
{
    /// <summary>Set NTFYTRAY_DATA to run a separate copy that leaves your real one alone.</summary>
    public static readonly string? Override = Environment.GetEnvironmentVariable("NTFYTRAY_DATA");

    static readonly string AppData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);

    public static readonly string Folder = Override ?? Path.Combine(AppData, "ntfy");

    /// <summary>Versions up to 1.0.0 kept their data in %APPDATA%\ntfy-desktop.</summary>
    public static void MoveOldData()
    {
        if (Override is not null) return;
        try { DataFolder.MoveFrom(Path.Combine(AppData, "ntfy-desktop"), Folder); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Program.Log(e); }
    }

    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    public static bool Exists(string file) => File.Exists(Path.Combine(Folder, file));

    public static T Load<T>(string file) where T : new()
    {
        var path = Path.Combine(Folder, file);
        if (!File.Exists(path)) return new T();
        try { return JsonSerializer.Deserialize<T>(File.ReadAllText(path)) ?? new T(); }
        catch (JsonException)
        {
            File.Copy(path, path + ".bad", overwrite: true);
            return new T();
        }
    }

    public static void Save<T>(string file, T value)
    {
        Directory.CreateDirectory(Folder);
        var path = Path.Combine(Folder, file);
        File.WriteAllText(path + ".tmp", JsonSerializer.Serialize(value));
        File.Move(path + ".tmp", path, overwrite: true);
    }

    public static bool StartsAtLogin
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue("ntfy-desktop") is not null;
        }
        set
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (value) key.SetValue("ntfy-desktop", $"\"{Environment.ProcessPath}\" --background");
            else key.DeleteValue("ntfy-desktop", throwOnMissingValue: false);
        }
    }
}
