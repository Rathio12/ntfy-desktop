using System.Net;
using System.Net.Http.Headers;
using NtfyTray.Core;

namespace NtfyTray.Core.Tests;

public class ServerTests
{
    [Theory]
    [InlineData("ntfy.example.com", "https://ntfy.example.com")]
    [InlineData(" https://Ntfy.Example.com/ ", "https://ntfy.example.com")]
    [InlineData("http://192.168.1.5:8080", "http://192.168.1.5:8080")]
    [InlineData("https://example.com/ntfy/", "https://example.com/ntfy")]
    [InlineData("ftp://example.com", null)]
    [InlineData("https://user:pw@example.com", null)]
    [InlineData("https://example.com/?a=1", null)]
    [InlineData("not a server", null)]
    [InlineData("", null)]
    public void Server_addresses_are_tidied_up(string typed, string? expected) =>
        Assert.Equal(expected, Servers.Normalize(typed));

    [Fact]
    public void A_username_means_basic_login()
    {
        var header = Servers.Login("phil", "pässword")!;

        Assert.Equal("Basic", header.Scheme);
        Assert.Equal("phil:pässword", System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(header.Parameter!)));
    }

    [Fact]
    public void A_secret_without_a_username_is_an_access_token() =>
        Assert.Equal("Bearer tk_abc", Servers.Login(null, "tk_abc")!.ToString());

    [Fact]
    public void No_secret_means_no_login() => Assert.Null(Servers.Login("", ""));

    sealed class Answer(HttpStatusCode code) : HttpMessageHandler
    {
        public HttpRequestMessage? Request;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Request = request;
            return Task.FromResult(new HttpResponseMessage(code));
        }
    }

    [Theory]
    [InlineData(HttpStatusCode.OK, null)]
    [InlineData(HttpStatusCode.Unauthorized, "wrong")]
    [InlineData(HttpStatusCode.NotFound, "could not be checked")]
    public async Task A_login_can_be_checked(HttpStatusCode code, string? expected)
    {
        var server = new Answer(code);

        var error = await Servers.Check(new HttpClient(server), "https://example.com", Servers.Login(null, "tk"));

        Assert.Equal("https://example.com/v1/account", server.Request!.RequestUri!.ToString());
        if (expected is null) Assert.Null(error);
        else Assert.Contains(expected, error);
    }

    [Fact]
    public void Each_server_is_resumed_from_its_own_point()
    {
        var feed = new Feed();
        feed.Add(new NtfyMessage { Id = "a", Time = 500, Server = "https://one" }, "https://one");
        feed.Opened(900, "https://two");

        Assert.EndsWith("since=500", feed.StreamUrl("https://one", ["t"]));
        Assert.EndsWith("since=900", feed.StreamUrl("https://two", ["t"]));
        Assert.DoesNotContain("since", feed.StreamUrl("https://three", ["t"]));
    }

    [Fact]
    public void History_from_before_several_servers_resumes_where_it_was() =>
        Assert.EndsWith("since=300", new Feed { Since = 300 }.StreamUrl("https://ntfy.sh", ["t"]));

    [Fact]
    public void Topics_are_grouped_by_server_and_older_ones_keep_the_default()
    {
        List<Topic> topics = [new() { Name = "a" }, new() { Name = "b", Server = "https://mine" }];

        Assert.True(Topic.Adopt(topics, "https://ntfy.sh/"));

        Assert.Equal(["https://ntfy.sh", "https://mine"], topics.Select(t => t.Server));
        Assert.Same(topics[1], Topic.Find(topics, new NtfyMessage { Topic = "b", Server = "https://mine" }));
        Assert.Null(Topic.Find(topics, new NtfyMessage { Topic = "b", Server = "https://ntfy.sh" }));
    }

    [Fact]
    public async Task Every_server_gets_its_own_connection_and_login()
    {
        var requests = new System.Collections.Concurrent.ConcurrentBag<HttpRequestMessage>();
        var handler = new PerServer(requests);
        var subscriptions = new Subscriptions(new HttpClient(handler), new Feed(), () =>
        [
            new("https://one", ["a"], null),
            new("https://two", ["b", "c"], new AuthenticationHeaderValue("Bearer", "tk")),
        ]);
        var got = new List<string?>();
        var both = new TaskCompletionSource();
        subscriptions.Received += (m, _) =>
        {
            lock (got) got.Add(m.Server);
            if (got.Count == 2) both.SetResult();
        };

        subscriptions.Restart();
        await both.Task.WaitAsync(TimeSpan.FromSeconds(10));
        subscriptions.Stop();

        Assert.Equal(["https://one", "https://two"], got.Order());
        Assert.Null(requests.First(r => r.RequestUri!.Host == "one").Headers.Authorization);
        var second = requests.First(r => r.RequestUri!.Host == "two");
        Assert.Equal("/b,c/json", second.RequestUri!.AbsolutePath);
        Assert.Equal("Bearer tk", second.Headers.Authorization!.ToString());
    }

    sealed class PerServer(System.Collections.Concurrent.ConcurrentBag<HttpRequestMessage> requests) : HttpMessageHandler
    {
        readonly HashSet<string> served = [];
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            requests.Add(request);
            var host = request.RequestUri!.Host;
            lock (served)
            {
                if (served.Add(host))
                {
                    return new HttpResponseMessage(HttpStatusCode.OK)
                    {
                        Content = new StringContent($$"""
                            {"id":"o","time":100,"event":"open"}
                            {"id":"{{host}}","time":101,"event":"message","topic":"{{(host == "one" ? "a" : "b")}}"}

                            """),
                    };
                }
            }
            await Task.Delay(Timeout.Infinite, ct);
            throw new InvalidOperationException();
        }
    }
}
