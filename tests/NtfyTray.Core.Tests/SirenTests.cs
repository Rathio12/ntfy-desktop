using System.Text;
using NtfyTray.Core;

namespace NtfyTray.Core.Tests;

public class SirenTests
{
    static short[] Samples(byte[] wav) =>
        Enumerable.Range(0, (wav.Length - 44) / 2).Select(i => BitConverter.ToInt16(wav, 44 + i * 2)).ToArray();

    static readonly int Slot = Siren.SampleRate / 8; // one beep and its gap

    [Fact]
    public void Is_a_well_formed_two_second_wav()
    {
        var wav = Siren.Wav();

        Assert.Equal("RIFF", Encoding.ASCII.GetString(wav, 0, 4));
        Assert.Equal("WAVE", Encoding.ASCII.GetString(wav, 8, 4));
        Assert.Equal(wav.Length - 8, BitConverter.ToInt32(wav, 4));
        Assert.Equal(wav.Length - 44, BitConverter.ToInt32(wav, 40));
        Assert.Equal(Siren.SampleRate * 2, Samples(wav).Length);
    }

    [Fact]
    public void Is_loud_from_the_first_instant() =>
        Assert.True(Samples(Siren.Wav()).Take(Siren.SampleRate / 100).Max() > short.MaxValue * 0.8);

    [Fact]
    public void Beeps_with_gaps_between() =>
        Assert.All(Samples(Siren.Wav()).Skip(Slot * 4 / 5).Take(Slot / 6), sample => Assert.Equal(0, sample));

    [Fact]
    public void Neighbouring_beeps_differ_in_pitch()
    {
        var samples = Samples(Siren.Wav());
        int Crossings(int slot) => Enumerable.Range(slot * Slot + 1, Slot / 2)
            .Count(i => samples[i - 1] < 0 != samples[i] < 0);

        Assert.True(Crossings(1) > Crossings(0) * 1.25);
    }
}
