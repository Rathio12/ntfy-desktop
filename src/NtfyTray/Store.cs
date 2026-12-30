using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Win32;
using NtfyTray.Core;

namespace NtfyTray;

sealed class Settings
{
    public string Server { get; set; } = "https://ntfy.sh";
    public List<Topic> Topics { get; set; } = [];
    /// <summary>Own popups that stay until clicked, instead of Windows notifications.</summary>
    public bool StickyPopups { get; set; } = true;
    /// <summary>Device name of the screen for those popups; null means the main screen.</summary>
    public string? PopupScreen { get; set; }
    public bool AutoUpdate { get; set; } = true;
    /// <summary>Encrypted for the current Windows user.</summary>
    public string? ProtectedToken { get; set; }

    public List<WebhookSetting> Webhooks { get; set; } = [];

    public string? GetToken() => Secret.Read(ProtectedToken);
    public void SetToken(string token) => ProtectedToken = Secret.Protect(token);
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

    public static readonly string Folder = Override ?? Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ntfy-desktop");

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
