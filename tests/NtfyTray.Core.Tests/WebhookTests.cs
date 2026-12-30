using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using NtfyTray.Core;

namespace NtfyTray.Core.Tests;

public class WebhookTests
{
    static NtfyMessage Alert(int priority = 3, string title = "Disk full", string body = "3% left") =>
        new() { Id = "a", Time = 100, Event = "message", Topic = "backups", Title = title, Message = body, Priority = priority };

    static JsonElement Body(string url, NtfyMessage m) => JsonDocument.Parse(Webhook.Payload(url, m)).RootElement;

    [Fact]
    public void Discord_gets_an_embed_that_cannot_ping_anyone()
    {
        var body = Body("https://discord.com/api/webhooks/1/x", Alert(5, body: "@everyone"));

        var embed = body.GetProperty("embeds")[0];
        Assert.Equal("Disk full", embed.GetProperty("title").GetString());
        Assert.Equal("@everyone", embed.GetProperty("description").GetString());
        Assert.Empty(body.GetProperty("allowed_mentions").GetProperty("parse").EnumerateArray());
    }

    [Fact]
    public void Discord_limits_are_respected()
    {
        var embed = Body("https://discord.com/api/webhooks/1/x", Alert(title: new string('t', 500), body: new string('b', 9000)))
            .GetProperty("embeds")[0];
        Assert.Equal(256, embed.GetProperty("title").GetString()!.Length);
        Assert.Equal(4096, embed.GetProperty("description").GetString()!.Length);
    }

    [Fact]
    public void Slack_text_cannot_smuggle_in_a_channel_ping()
    {
        var text = Body("https://hooks.slack.com/services/x", Alert(body: "<!channel> & more")).GetProperty("text").GetString()!;
        Assert.Contains("&lt;!channel&gt; &amp; more", text);
    }

    [Theory]
    [InlineData("https://x.webhook.office.com/webhookb2/1")]
    [InlineData("https://prod-1.westeurope.logic.azure.com/workflows/1")]
    public void Teams_gets_a_card(string url)
    {
        var attachment = Body(url, Alert()).GetProperty("attachments")[0];
        Assert.Equal("application/vnd.microsoft.card.adaptive", attachment.GetProperty("contentType").GetString());
    }

    [Fact]
    public void Anything_else_gets_the_alert_as_plain_json()
    {
        var body = Body("https://example.com/hook", Alert(4));
        Assert.Equal("backups", body.GetProperty("topic").GetString());
        Assert.Equal(4, body.GetProperty("priority").GetInt32());
        Assert.Contains("3% left", body.GetProperty("text").GetString());
    }

    [Theory]
    [InlineData(2, false, 0, false)]
    [InlineData(4, false, 0, true)]
    [InlineData(5, true, 0, false)]
    [InlineData(5, false, 500, false)]
    public void Forwards_by_priority_but_never_muted_or_old_messages(int priority, bool muted, long addedAt, bool wanted) =>
        Assert.Equal(wanted, Webhook.Wants(3, Alert(priority), new Topic { Name = "backups", Muted = muted, AddedAt = addedAt }));

    sealed class Handler(params HttpStatusCode[] codes) : HttpMessageHandler
    {
        public int Calls;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Task.FromResult(new HttpResponseMessage(codes[Math.Min(Calls++, codes.Length - 1)]));
    }

    static WebhookSender Sender(HttpMessageHandler handler) => new(new HttpClient(handler)) { Delay = _ => Task.CompletedTask };

    [Fact]
    public async Task Waits_out_a_rate_limit_and_delivers()
    {
        var handler = new Handler(HttpStatusCode.TooManyRequests, HttpStatusCode.NoContent);
        Assert.Null(await Sender(handler).Send("https://example.com/h", Alert()));
        Assert.Equal(2, handler.Calls);
    }

    [Fact]
    public async Task A_wrong_address_is_reported_without_retrying_or_revealing_it()
    {
        var handler = new Handler(HttpStatusCode.NotFound);
        var error = await Sender(handler).Send("https://example.com/secret-token", Alert());
        Assert.Contains("404", error);
        Assert.DoesNotContain("secret-token", error);
        Assert.Equal(1, handler.Calls);
    }

    [Theory]
    [InlineData("file:///c:/x")]
    [InlineData("not a url")]
    public async Task Only_web_addresses_are_used(string url) =>
        Assert.NotNull(await Sender(new Handler(HttpStatusCode.OK)).Send(url, Alert()));

    [Fact]
    public async Task The_test_alert_arrives_at_a_real_listening_server()
    {
        var port = FreePort();
        using var server = new HttpListener();
        server.Prefixes.Add($"http://localhost:{port}/");
        server.Start();
        var received = Task.Run(async () =>
        {
            var context = await server.GetContextAsync();
            var body = await new StreamReader(context.Request.InputStream, Encoding.UTF8).ReadToEndAsync();
            context.Response.StatusCode = 204;
            context.Response.Close();
            return body;
        });

        var error = await new WebhookSender(new HttpClient())
            .Send($"http://localhost:{port}/hook", AlertRouter.Notice("Test alarm", "Hello", 5));

        Assert.Null(error);
        Assert.Contains("Test alarm", await received.WaitAsync(TimeSpan.FromSeconds(5)));
    }

    static int FreePort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }
}
