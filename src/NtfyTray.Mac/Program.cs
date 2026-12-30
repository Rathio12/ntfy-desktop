using Avalonia;
using Avalonia.Controls;

namespace NtfyDesktop.Mac;

static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        Directory.CreateDirectory(MacStore.Folder);
        FileStream single;
        try
        {
            single = new FileStream(Path.Combine(MacStore.Folder, "lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }
        catch (IOException) { return; } // Already running; its icon is in the menu bar.

        using (single)
        {
            AppBuilder.Configure<App>().UsePlatformDetect()
                .StartWithClassicDesktopLifetime(args, ShutdownMode.OnExplicitShutdown);
        }
    }
}
