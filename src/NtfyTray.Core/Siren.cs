using System.Text;

namespace NtfyTray.Core;

/// <summary>The priority 5 alarm: two seconds of rapid, harsh, high beeps.</summary>
public static class Siren
{
    public const int SampleRate = 44100;

    public static byte[] Wav()
    {
        var count = SampleRate * 2; // two seconds
        var data = count * 2; // 16 bit mono
        using var stream = new MemoryStream();
        using var w = new BinaryWriter(stream);
        w.Write(Encoding.ASCII.GetBytes("RIFF"));
        w.Write(36 + data);
        w.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
        w.Write(16);
        w.Write((short)1); // PCM
        w.Write((short)1); // mono
        w.Write(SampleRate);
        w.Write(SampleRate * 2);
        w.Write((short)2);
        w.Write((short)16);
        w.Write(Encoding.ASCII.GetBytes("data"));
        w.Write(data);
        var slot = SampleRate / 8; // 16 beeps in all
        for (var i = 0; i < count; i++)
        {
            var pitch = i / slot % 2 == 0 ? 1800 : 2500; // every other beep is higher
            var high = i * (long)pitch * 2 / SampleRate % 2 == 0;
            var beeping = i % slot < slot * 3 / 4;
            w.Write((short)(!beeping ? 0 : high ? 29000 : -29000));
        }
        w.Flush();
        return stream.ToArray();
    }
}
