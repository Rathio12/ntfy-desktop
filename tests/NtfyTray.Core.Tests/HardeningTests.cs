using System.Net;
using System.Net.NetworkInformation;
using NtfyTray.Core;

namespace NtfyTray.Core.Tests;

public class HardeningTests
{
    // A screen of 1x1 with one frame of the given size, after a colour table and an extension.
    static byte[] Gif(int screen, int left, int width) =>
    [
        .. "GIF89a"u8, (byte)screen, 0, (byte)screen, 0, 0x80, 0, 0,
        0, 0, 0, 255, 255, 255,
        0x21, 0xF9, 4, 0, 0, 0, 0, 0,
        0x2C, (byte)left, 0, 0, 0, (byte)width, (byte)(width >> 8), (byte)width, (byte)(width >> 8), 0,
        2, 2, 0x44, 0x01, 0,
        0x3B,
    ];

    [Fact]
    public void Every_gif_frame_must_lie_inside_the_picture()
    {
        Assert.True(Pictures.Fits(Gif(screen: 10, left: 0, width: 10)));
        Assert.False(Pictures.Fits(Gif(screen: 1, left: 0, width: 60000)));
        Assert.False(Pictures.Fits(Gif(screen: 10, left: 5, width: 10)));
        Assert.False(Pictures.Fits([.. "GIF89a"u8, 10, 0, 10, 0, 0, 0, 0])); // No frame at all.
    }

    // Markers without a length would let a fake small header be read past the real, huge one.
    [Theory]
    [InlineData(0x01)]
    [InlineData(0xD0)]
    [InlineData(0xD8)]
    [InlineData(0xDA)]
    [InlineData(0x00)]
    public void Jpeg_with_odd_markers_before_its_size_is_refused(int marker) => Assert.False(Pictures.Fits(
        [0xFF, 0xD8, 0xFF, (byte)marker, 0, 2, 0xFF, 0xC0, 0, 11, 8, 0, 10, 0, 10, 1, 0, 0, 0]));

    [Theory]
    [InlineData("http://[64:ff9b::c0a8:101]/x")] // NAT64 of 192.168.1.1
    [InlineData("http://[2002:c0a8:101::1]/x")] // 6to4 of 192.168.1.1
    [InlineData("http://[::c0a8:101]/x")]
    public async Task Local_addresses_wrapped_in_ipv6_are_still_local(string url) => Assert.True(await Buttons.IsLocal(url));

    [Fact]
    public async Task Addresses_of_this_computer_are_local_even_when_public()
    {
        var own = NetworkInterface.GetAllNetworkInterfaces()
            .SelectMany(n => n.GetIPProperties().UnicastAddresses)
            .Select(a => a.Address)
            .ToList();

        foreach (var address in own)
        {
            var host = address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6
                ? $"[{new IPAddress(address.GetAddressBytes())}]" : address.ToString();
            Assert.True(await Buttons.IsLocal($"http://{host}/x"), host);
        }
    }
}
