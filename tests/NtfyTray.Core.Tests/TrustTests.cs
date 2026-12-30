using System.Net;
using NtfyTray.Core;

namespace NtfyTray.Core.Tests;

public class TrustTests
{
    [Fact]
    public void One_server_cannot_hide_anothers_alert_by_reusing_its_id()
    {
        var feed = new Feed();
        Assert.True(feed.Add(new NtfyMessage { Id = "a", Server = "https://one" }, "https://one"));
        Assert.True(feed.Add(new NtfyMessage { Id = "a", Server = "https://two" }, "https://two"));
        Assert.False(feed.Add(new NtfyMessage { Id = "a", Server = "https://two" }, "https://two"));
    }

    [Fact]
    public void Messages_seen_before_the_upgrade_are_not_repeated()
    {
        var feed = new Feed { Since = 50, Seen = ["a"], Messages = [new() { Id = "a", Time = 50 }] };

        feed.Adopt("https://ntfy.sh");

        Assert.False(feed.Add(new NtfyMessage { Id = "a", Server = "https://ntfy.sh" }, "https://ntfy.sh"));
        Assert.Equal("https://ntfy.sh", feed.Messages[0].Server);
    }

    sealed class Once(string body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) });
    }

    [Fact]
    public async Task A_topic_that_was_not_asked_for_is_dropped()
    {
        var handler = new Once("""
            {"id":"o","time":100,"event":"open"}
            {"id":"x","time":101,"event":"message","topic":"someone-elses"}
            {"id":"y","time":102,"event":"message","topic":"mine"}

            """);
        using var stop = new CancellationTokenSource();
        var got = new List<string>();
        var listener = new Listener(new HttpClient(handler), new Feed(), () => ("https://one", ["mine"], null))
        {
            Delay = (_, _) => { stop.Cancel(); return Task.CompletedTask; },
        };
        listener.Received += (m, _) => got.Add(m.Id);

        await listener.RunAsync(stop.Token).WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Equal(["y"], got);
    }

    [Theory]
    [InlineData("", "https://ntfy.sh")]
    [InlineData("Mine.example/", "https://mine.example")]
    [InlineData("https://me:pw@mine.example", "https://me:pw@mine.example")] // Never swapped for another host.
    public void A_saved_server_is_never_replaced_by_a_different_one(string saved, string expected) =>
        Assert.Equal(expected, Servers.Saved(saved));

    [Fact]
    public void Cards_name_the_server_unless_it_is_ntfy_sh()
    {
        Assert.Equal("t", Display.Source(new NtfyMessage { Topic = "t", Server = "https://ntfy.sh" }));
        Assert.Equal("t on mine.example", Display.Source(new NtfyMessage { Topic = "t", Server = "https://mine.example" }));
    }
}
