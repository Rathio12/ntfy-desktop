using System.Diagnostics;
using NtfyTray.Core;

namespace NtfyTray;

/// <summary>
/// Fetches newer releases and swaps the installed program for them, once nothing is on screen.
/// Only the installed copy updates itself; builds run from elsewhere are left alone.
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
    readonly System.Windows.Forms.Timer timer = new() { Interval = 60_000 };
    DateTime nextCheck = DateTime.MinValue;
    string? staged;
    bool busy;

    public SelfUpdate(Func<bool> enabled, Func<bool> idle, Action restart)
    {
        if (!Installed) return;
        TryDelete(Exe + ".old"); // Left behind by the update that started this copy.
        timer.Tick += async (_, _) =>
        {
            if (busy || !enabled()) return;
            busy = true;
            try
            {
                if (staged is null && DateTime.UtcNow >= nextCheck)
                {
                    nextCheck = DateTime.UtcNow.AddDays(1);
                    if (await updates.Check() is { } release) staged = await updates.Download(release, Folder);
                }
                if (staged is not null && idle()) Apply(restart);
            }
            catch (Exception e)
            {
                Program.Log(e); // Tried again tomorrow; the current version keeps running.
                staged = null;
            }
            finally { busy = false; }
        };
        timer.Start();
    }

    void Apply(Action restart)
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
