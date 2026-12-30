using System.Diagnostics;
using NtfyTray.Core;

namespace NtfyTray;

/// <summary>
/// Looks for newer releases at startup and every few hours, and swaps the installed program for
/// them once nothing is on screen, or at once when asked. Builds run from elsewhere are only told.
/// </summary>
sealed class SelfUpdate
{
    static readonly string Folder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "ntfy-desktop");

    static string Exe => Environment.ProcessPath!;

    public static bool Installed => string.Equals(
        Exe, Path.Combine(Folder, "ntfy-desktop.exe"), StringComparison.OrdinalIgnoreCase);

    readonly Updates updates = new(new HttpClient(), typeof(SelfUpdate).Assembly.GetName().Version is { } v
        ? new Version(v.Major, v.Minor, v.Build)
        : new Version(0, 0, 0));
    readonly System.Windows.Forms.Timer timer = new() { Interval = 3000 }; // First look soon after start.
    readonly Func<bool> automatic, idle;
    readonly Action restart;
    DateTime nextCheck = DateTime.MinValue;
    Release? available;
    Version? announced;
    string? staged;
    bool busy, asked;

    public event Action<Release>? Found;
    public event Action? Failed;

    public SelfUpdate(Func<bool> automatic, Func<bool> idle, Action restart)
    {
        this.automatic = automatic;
        this.idle = idle;
        this.restart = restart;
        if (Installed) TryDelete(Exe + ".old"); // Left behind by the update that started this copy.
        timer.Tick += async (_, _) => await Step();
        timer.Start();
    }

    public async void InstallNow()
    {
        asked = true;
        await Step();
    }

    async Task Step()
    {
        timer.Interval = 30_000;
        if (busy) return;
        busy = true;
        try
        {
            if (DateTime.UtcNow >= nextCheck) await Look();
            if (available is null || !Installed || !(asked || automatic())) return;
            staged ??= await updates.Download(available, Folder);
            if (asked || idle()) Apply();
        }
        catch (Exception e)
        {
            Program.Log(e); // The current version keeps running.
            staged = null;
            available = null;
            nextCheck = DateTime.UtcNow.AddHours(1);
            if (asked) Failed?.Invoke();
            asked = false;
        }
        finally { busy = false; }
    }

    async Task Look()
    {
        try
        {
            available = await updates.Check();
            nextCheck = DateTime.UtcNow.AddHours(6);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            nextCheck = DateTime.UtcNow.AddMinutes(2); // Often the network is not up yet at sign-in.
            return;
        }
        if (available is null || available.Version == announced) return;
        announced = available.Version;
        Found?.Invoke(available);
    }

    void Apply()
    {
        // Windows lets a running program be renamed, though not overwritten.
        var old = Exe + ".old";
        File.Move(Exe, old, overwrite: true);
        try
        {
            File.Move(staged!, Exe);
            Process.Start(Exe, "--background --updated");
        }
        catch
        {
            File.Move(old, Exe, overwrite: true);
            throw;
        }
        timer.Stop();
        restart();
    }

    static void TryDelete(string file)
    {
        try { File.Delete(file); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Program.Log(e); }
    }
}
