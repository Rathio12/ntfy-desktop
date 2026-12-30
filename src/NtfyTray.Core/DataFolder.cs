namespace NtfyTray.Core;

public static class DataFolder
{
    /// <summary>Brings settings and history over from the folder an earlier version used.</summary>
    public static void MoveFrom(string old, string folder)
    {
        // A settings file in the new folder means the move already happened.
        if (!File.Exists(Path.Combine(old, "settings.json")) || File.Exists(Path.Combine(folder, "settings.json"))) return;
        Directory.CreateDirectory(folder);
        // Settings last, so a move cut short is tried again.
        foreach (var file in new[] { "history.json", "settings.json" })
        {
            var from = Path.Combine(old, file);
            if (File.Exists(from)) File.Move(from, Path.Combine(folder, file), overwrite: true);
        }
    }
}
