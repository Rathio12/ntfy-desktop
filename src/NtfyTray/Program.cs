namespace NtfyTray;

static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        var name = Store.Override is null ? "ntfy-desktop" : "ntfy-desktop.Test";
        using var mutex = new Mutex(true, name, out var first);
        using var showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, name + ".Show");
        if (!first && args.Contains("--updated"))
        {
            // Started by the version being replaced, which is still closing.
            try { first = mutex.WaitOne(TimeSpan.FromSeconds(30)); }
            catch (AbandonedMutexException) { first = true; }
        }
        if (!first)
        {
            // Already running: ask that copy to open its window.
            showSignal.Set();
            return;
        }

        // Must come first: it throws once any window exists on this thread.
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        ApplicationConfiguration.Initialize();
        Store.MoveOldData(); // Before anything reads the settings.
        Application.SetColorMode(SystemColorMode.Dark); // Scrollbars, menus and dialogs.
        Application.ThreadException += (_, e) =>
        {
            Log(e.Exception);
            MessageBox.Show(e.Exception.Message, "ntfy-desktop");
        };
        Application.Run(new TrayApp(!args.Contains("--background"), showSignal));
    }

    public static void Log(Exception e)
    {
        try
        {
            Directory.CreateDirectory(Store.Folder);
            File.AppendAllText(Path.Combine(Store.Folder, "error.log"), $"{DateTime.Now:O} {e}\n");
        }
        catch (IOException) { }
    }
}
