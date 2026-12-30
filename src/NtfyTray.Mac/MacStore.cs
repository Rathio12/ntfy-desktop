using System.Diagnostics;
using System.Text.Json;
using NtfyTray.Core;

namespace NtfyDesktop.Mac;

sealed class Settings
{
    public string Server { get; set; } = "https://ntfy.sh";
    public List<Topic> Topics { get; set; } = [];
    /// <summary>Kept in settings.json, which only the current user can read.</summary>
    public string? Token { get; set; }
    public string? PopupScreen { get; set; }
    public List<WebhookSetting> Webhooks { get; set; } = [];
}

sealed class WebhookSetting
{
    public string Url { get; set; } = "";
    public int MinPriority { get; set; } = 1;
}

static class MacStore
{
    public static readonly string? Override = Environment.GetEnvironmentVariable("NTFYTRAY_DATA");

    /// <summary>~/Library/Application Support/ntfy-desktop on macOS.</summary>
    public static readonly string Folder = Override ?? Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ntfy-desktop");

    static string LoginItem => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        "Library", "LaunchAgents", LaunchAgent.Label + ".plist");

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
        try
        {
            var path = Path.Combine(Folder, file);
            File.WriteAllText(path + ".tmp", JsonSerializer.Serialize(value));
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(path + ".tmp", UnixFileMode.UserRead | UnixFileMode.UserWrite);
            }
            File.Move(path + ".tmp", path, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log(e); }
    }

    public static bool StartsAtLogin
    {
        get => File.Exists(LoginItem);
        set
        {
            if (!value) File.Delete(LoginItem);
            else
            {
                Directory.CreateDirectory(Path.GetDirectoryName(LoginItem)!);
                File.WriteAllText(LoginItem, LaunchAgent.Plist(Environment.ProcessPath!));
            }
        }
    }

    public static void OpenLink(string url)
    {
        if (Display.IsWebLink(url)) Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
    }

    public static void Log(Exception e)
    {
        try { File.AppendAllText(Path.Combine(Folder, "error.log"), $"{DateTime.Now:O} {e}\n"); }
        catch (IOException) { }
    }
}

/// <summary>Plays through macOS's own afplay.</summary>
static class Sounds
{
    const string Player = "/usr/bin/afplay";

    static Process? alarm;

    static bool AlarmRinging => alarm is { HasExited: false };

    public static void Play(int priority)
    {
        if (!File.Exists(Player) || priority < 3) return;
        if (priority >= 5)
        {
            StopAlarm();
            var file = Path.Combine(MacStore.Folder, "alarm.wav");
            File.WriteAllBytes(file, Siren.Wav());
            alarm = Process.Start(Player, [file]);
        }
        else if (!AlarmRinging)
        {
            Process.Start(Player, [$"/System/Library/Sounds/{(priority == 4 ? "Sosumi" : "Glass")}.aiff"])?.Dispose();
        }
    }

    public static void StopAlarm()
    {
        if (AlarmRinging) alarm!.Kill();
    }
}
