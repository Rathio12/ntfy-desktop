using System.Net;
using System.Net.Sockets;
using NtfyTray.Core;

namespace NtfyTray.Core.Tests;

public class LocalNetworkTests
{
    /// <summary>Answers one request on this computer.</summary>
    static (string Url, TcpListener Server) Local()
    {
        var server = new TcpListener(IPAddress.Loopback, 0);
        server.Start();
        _ = Task.Run(async () =>
        {
            using var client = await server.AcceptTcpClientAsync();
            var stream = client.GetStream();
            await stream.ReadAsync(new byte[4096]);
            await stream.WriteAsync("HTTP/1.1 200 OK\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"u8.ToArray());
        });
        return ($"http://localhost:{((IPEndPoint)server.LocalEndpoint).Port}/x", server);
    }

    static MessageButton Request(string url) => new("Go", url, new NtfyAction { Action = "http" });

    // The check is made on the address actually connected to, so a name that changes its answer
    // between the question and the request gains nothing.
    [Fact]
    public async Task An_unconfirmed_request_never_connects_into_your_network()
    {
        var (url, server) = Local();

        var error = await Buttons.Send(Buttons.Client(confirmed: false), Request(url));

        Assert.NotNull(error);
        Assert.False(server.Pending());
        server.Stop();
    }

    [Fact]
    public async Task A_confirmed_request_does()
    {
        var (url, server) = Local();

        Assert.Null(await Buttons.Send(Buttons.Client(confirmed: true), Request(url)));
        server.Stop();
    }
}
