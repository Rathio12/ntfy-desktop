using NtfyTray.Core;

namespace NtfyTray.Core.Tests;

public class DataFolderTests
{
    static string Temp() => Directory.CreateTempSubdirectory().FullName;

    [Fact]
    public void Settings_and_history_move_to_the_new_folder()
    {
        var old = Temp();
        var now = Path.Combine(Temp(), "ntfy");
        File.WriteAllText(Path.Combine(old, "settings.json"), "s");
        File.WriteAllText(Path.Combine(old, "history.json"), "h");

        DataFolder.MoveFrom(old, now);

        Assert.Equal("s", File.ReadAllText(Path.Combine(now, "settings.json")));
        Assert.Equal("h", File.ReadAllText(Path.Combine(now, "history.json")));
        Assert.False(File.Exists(Path.Combine(old, "settings.json")));
    }

    [Fact]
    public void Newer_settings_are_never_overwritten()
    {
        var old = Temp();
        var now = Temp();
        File.WriteAllText(Path.Combine(old, "settings.json"), "old");
        File.WriteAllText(Path.Combine(now, "settings.json"), "new");

        DataFolder.MoveFrom(old, now);

        Assert.Equal("new", File.ReadAllText(Path.Combine(now, "settings.json")));
    }

    [Fact]
    public void Nothing_to_move_is_fine() => DataFolder.MoveFrom(Path.Combine(Temp(), "none"), Temp());
}
