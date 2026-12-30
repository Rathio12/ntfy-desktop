using System.Net;
using NtfyTray.Core;

namespace NtfyTray.Core.Tests;

public class ListenerTests
{
    sealed class FakeServer(params Func<HttpResponseMessage>[] responses) : HttpMessageHandler
    {
        public List<HttpRequestMessage> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Requests.Add(request);
            var i = Math.Min(Requests.Count, responses.Length) - 1;
            return Task.FromResult(responses[i]());
        }
    }

    static Func<HttpResponseMessage> Lines(params string[] lines) =>
        () => new(HttpStatusCode.OK) { Content = new StringContent(string.Join("\n", lines) + "\n") };

    const string Open = """{"id":"o","time":100,"event":"open","topic":"t"}""";

    static async Task<(List<(string Id, bool Missed)> Got, List<string> Status, FakeServer Server)> Run(
        int connections, params Func<HttpResponseMessage>[] responses)
    {
        var server = new FakeServer(responses);
        var feed = new Feed();
        var got = new List<(string, bool)>();
        var status = new List<string>();
        using var stop = new CancellationTokenSource();
        var listener = new Listener(new HttpClient(server), feed, () => ("https://ntfy.sh", ["t"], Servers.Login(null, "tok")))
        {
            Delay = (_, _) =>
            {
                if (server.Requests.Count >= connections) stop.Cancel();
                return Task.CompletedTask;
            },
        };
        listener.Received += (m, missed) => got.Add((m.Id, missed));
        listener.StatusChanged += status.Add;
        await listener.RunAsync(stop.Token).WaitAsync(TimeSpan.FromSeconds(10));
        return (got, status, server);
    }

    [Fact]
    public async Task Delivers_messages_and_marks_the_ones_sent_while_away()
    {
        var (got, status, server) = await Run(1, Lines(Open,
            """{"id":"old","time":50,"event":"message","topic":"t"}""",
            """{"id":"k","time":101,"event":"keepalive","topic":"t"}""",
            """{"id":"new","time":102,"event":"message","topic":"t"}"""));

        Assert.Equal([("old", true), ("new", false)], got);
        Assert.Contains("Connected", status);
        Assert.Equal("Bearer tok", server.Requests[0].Headers.Authorization!.ToString());
    }

    [Fact]
    public async Task Reconnects_from_the_last_message_without_repeating_it()
    {
        var message = """{"id":"a","time":120,"event":"message","topic":"t"}""";
        var (got, _, server) = await Run(2, Lines(Open, message));

        Assert.Single(got);
        Assert.Equal("https://ntfy.sh/t/json?since=120", server.Requests[1].RequestUri!.ToString());
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden, "access token")]
    [InlineData(HttpStatusCode.TooManyRequests, "limit")]
    public async Task Explains_server_refusals_and_keeps_trying(HttpStatusCode code, string expected)
    {
        var (_, status, server) = await Run(2, () => new HttpResponseMessage(code));

        Assert.Contains(status, s => s.Contains(expected));
        Assert.Equal(2, server.Requests.Count);
    }

    [Fact]
    public async Task Survives_a_network_error()
    {
        var (got, _, _) = await Run(2,
            () => throw new HttpRequestException("offline"),
            Lines(Open, """{"id":"a","time":120,"event":"message","topic":"t"}"""));

        Assert.Single(got);
    }

    [Fact]
    public async Task Restart_cuts_a_retry_wait_short()
    {
        var server = new FakeServer(() => throw new HttpRequestException("offline"));
        using var stop = new CancellationTokenSource();
        Listener listener = null!;
        listener = new Listener(new HttpClient(server), new Feed(), () => ("https://ntfy.sh", ["t"], null))
        {
            Delay = (_, ct) =>
            {
                if (server.Requests.Count >= 2)
                {
                    stop.Cancel();
                    return Task.CompletedTask;
                }
                var waiting = Task.Delay(Timeout.Infinite, ct);
                listener.Restart(); // e.g. the PC woke up or the network came back
                return waiting;
            },
        };

        await listener.RunAsync(stop.Token).WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(2, server.Requests.Count);
    }
}
