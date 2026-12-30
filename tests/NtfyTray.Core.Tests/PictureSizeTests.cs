using System.Buffers.Binary;
using NtfyTray.Core;

namespace NtfyTray.Core.Tests;

public class PictureSizeTests
{
    public static byte[] Png(int width, int height)
    {
        var bytes = new byte[24];
        new byte[] { 0x89, (byte)'P', (byte)'N', (byte)'G', 13, 10, 26, 10, 0, 0, 0, 13, (byte)'I', (byte)'H', (byte)'D', (byte)'R' }.CopyTo(bytes, 0);
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(16), width);
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(20), height);
        return bytes;
    }

    static byte[] Gif(int width, int height) =>
        [.. "GIF89a"u8, (byte)width, (byte)(width >> 8), (byte)height, (byte)(height >> 8), 0, 0, 0,
            0x2C, 0, 0, 0, 0, (byte)width, (byte)(width >> 8), (byte)height, (byte)(height >> 8), 0, 2, 0, 0x3B];

    // An application segment to skip over, then the frame header.
    static byte[] Jpeg(int width, int height) =>
        [0xFF, 0xD8, 0xFF, 0xE0, 0, 4, 0, 0, 0xFF, 0xC2, 0, 11, 8,
            (byte)(height >> 8), (byte)height, (byte)(width >> 8), (byte)width, 1, 0, 0, 0];

    [Fact]
    public void Ordinary_pictures_are_decoded()
    {
        Assert.True(Pictures.Fits(Png(4000, 3000)));
        Assert.True(Pictures.Fits(Gif(640, 480)));
        Assert.True(Pictures.Fits(Jpeg(1920, 1080)));
    }

    // A few kilobytes can claim a size that would need gigabytes of memory.
    [Fact]
    public void Huge_or_unreadable_ones_are_not()
    {
        Assert.False(Pictures.Fits(Png(30000, 30000)));
        Assert.False(Pictures.Fits(Png(int.MaxValue, int.MaxValue)));
        Assert.False(Pictures.Fits(Gif(65535, 65535)));
        Assert.False(Pictures.Fits(Jpeg(60000, 60000)));
        Assert.False(Pictures.Fits(Png(0, 10)));
        Assert.False(Pictures.Fits([1, 2, 3]));
        Assert.False(Pictures.Fits([0xFF, 0xD8, 0xFF, 0xE0, 0, 0]));
    }
}
