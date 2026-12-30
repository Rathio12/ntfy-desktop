using System.Media;
using NtfyTray.Core;

namespace NtfyTray;

/// <summary>Louder sounds for higher priority, as on the phone. Priority 1 and 2 are silent.</summary>
static class Sounds
{
    static readonly SoundPlayer Alarm = new(new MemoryStream(Siren.Wav()));

    static long alarmEnds;

    static bool AlarmRinging => Environment.TickCount64 < alarmEnds;

    public static void Play(int priority)
    {
        if (priority >= 5)
        {
            alarmEnds = Environment.TickCount64 + 2000;
            Alarm.Play();
            return;
        }
        // Windows plays one of these at a time, so a lesser sound would cut the alarm off.
        if (AlarmRinging || priority < 3) return;

        var name = priority == 4 ? "Windows Exclamation.wav" : "Windows Notify System Generic.wav";
        var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Media", name);
        if (File.Exists(path))
        {
            using var player = new SoundPlayer(path);
            player.Play();
        }
        else SystemSounds.Exclamation.Play();
    }

    /// <summary>Cuts the alarm short when its popup is dismissed.</summary>
    public static void StopAlarm()
    {
        if (!AlarmRinging) return;
        alarmEnds = 0;
        Alarm.Stop();
    }
}
