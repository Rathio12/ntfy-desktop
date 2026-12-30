using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using NtfyTray.Core;

namespace NtfyTray.Core.Tests;

public class InteractionTests
{
    sealed class Server(Func<HttpResponseMessage>? answer = null) : HttpMessageHandler
    {
        public HttpRequestMessage? Request;
        public string? Body;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Request = request;
            Body = request.Content is null ? null : await request.Content.ReadAsStringAsync(ct);
            return answer?.Invoke() ?? new HttpResponseMessage(HttpStatusCode.OK);
        }
    }

    [Fact]
    public async Task A_message_is_published_with_the_login_of_its_server()
    {
        var server = new Server();
        var draft = new Draft("alerts", "Plattenplatz knapp", "Disk", 4, "warning, disk ,", "https://example.com");

        var error = await Publisher.Send(new HttpClient(server), "https://mine", Servers.Login(null, "tk"), draft);

        Assert.Null(error);
        Assert.Equal("https://mine/", server.Request!.RequestUri!.ToString());
        Assert.Equal("Bearer tk", server.Request.Headers.Authorization!.ToString());
        var sent = JsonDocument.Parse(server.Body!).RootElement;
        Assert.Equal("alerts", sent.GetProperty("topic").GetString());
        Assert.Equal("Plattenplatz knapp", sent.GetProperty("message").GetString());
        Assert.Equal(4, sent.GetProperty("priority").GetInt32());
        Assert.Equal(["warning", "disk"], sent.GetProperty("tags").EnumerateArray().Select(t => t.GetString()));
        Assert.Equal("https://example.com", sent.GetProperty("click").GetString());
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden, "not allowed")]
    [InlineData(HttpStatusCode.TooManyRequests, "limit")]
    [InlineData(HttpStatusCode.InternalServerError, "500")]
    public async Task A_refused_message_says_why(HttpStatusCode code, string expected)
    {
        var server = new Server(() => new HttpResponseMessage(code));

        var error = await Publisher.Send(new HttpClient(server), "https://mine", null, new Draft("t", "x"));

        Assert.Contains(expected, error);
    }

    static NtfyMessage With(params NtfyAction[] actions) => new() { Topic = "t", Actions = [.. actions] };

    [Fact]
    public void Buttons_come_from_the_actions_link_and_file()
    {
        var message = With(
            new NtfyAction { Action = "view", Label = "Dashboard", Url = "https://a.example" },
            new NtfyAction { Action = "http", Label = "Restart", Url = "https://b.example/restart" },
            new NtfyAction { Action = "broadcast", Label = "Android only" });
        message.Click = "https://c.example";
        message.Attachment = new NtfyAttachment { Url = "https://d.example/log.txt" };

        var buttons = Buttons.For(message);

        Assert.Equal(["Dashboard", "Restart", "Open link", "Open file"], buttons.Select(b => b.Label));
        Assert.False(buttons[0].IsRequest);
        Assert.True(buttons[1].IsRequest);
    }

    [Fact]
    public void Only_web_addresses_become_buttons() => Assert.Empty(Buttons.For(With(
        new NtfyAction { Action = "view", Label = "x", Url = "file:///c:/windows/system32/calc.exe" },
        new NtfyAction { Action = "http", Label = "y", Url = "ms-settings:" })));

    [Fact]
    public async Task An_http_button_sends_what_the_message_asked_for()
    {
        var server = new Server();
        var button = Buttons.For(With(new NtfyAction
        {
            Action = "http", Label = "Close", Url = "https://b.example/door", Method = "PUT", Body = "{\"open\":false}",
            Headers = new() { ["Authorization"] = "Bearer theirs", ["Content-Type"] = "application/json" },
        }))[0];

        Assert.Null(await Buttons.Send(new HttpClient(server), button));

        Assert.Equal(HttpMethod.Put, server.Request!.Method);
        Assert.Equal("Bearer theirs", server.Request.Headers.Authorization!.ToString());
        Assert.Equal("application/json", server.Request.Content!.Headers.ContentType!.MediaType);
        Assert.Equal("{\"open\":false}", server.Body);
    }

    [Fact]
    public void A_request_button_without_a_label_says_what_it_does() => Assert.Equal("Send request",
        Buttons.For(With(new NtfyAction { Action = "http", Url = "https://b.example" }))[0].Label);

    [Theory]
    [InlineData("http://127.0.0.1/x", true)]
    [InlineData("http://localhost:8080/x", true)]
    [InlineData("http://192.168.1.1/reboot", true)]
    [InlineData("http://10.0.0.5/x", true)]
    [InlineData("http://172.20.0.1/x", true)]
    [InlineData("http://169.254.169.254/x", true)]
    [InlineData("http://100.100.1.1/x", true)] // Tailscale and carrier networks.
    [InlineData("http://[::1]/x", true)]
    [InlineData("http://[fd00::1]/x", true)]
    [InlineData("http://no-such-host.invalid/x", true)]
    [InlineData("http://93.184.216.34/x", false)]
    public async Task Requests_into_your_own_network_are_confirmed_first(string url, bool local) =>
        Assert.Equal(local, await Buttons.IsLocal(url));

    static NtfyMessage Picture(string url, long? size = 10, string? type = "image/png") => new()
    {
        Server = "https://mine",
        Attachment = new NtfyAttachment { Url = url, Size = size, Type = type },
    };

    [Theory]
    [InlineData("https://mine/file/a.png", 10, "image/png", true)]
    [InlineData("https://mine/file/a.jpg", null, null, true)]
    [InlineData("https://mine/v1/account.png", 10, "image/png", false)] // Only attachments, never other addresses.
    [InlineData("https://mine/file/..%2Fv1/account.png", 10, "image/png", false)]
    [InlineData("https://mine/file/../v1/a.png", 10, "image/png", false)]
    [InlineData("https://elsewhere/a.png", 10, "image/png", false)] // Would tell a stranger's server you are online.
    [InlineData("http://mine/file/a.png", 10, "image/png", false)]
    [InlineData("https://mine/file/a.zip", 10, "application/zip", false)]
    [InlineData("https://mine/file/a.png", 9_000_000, "image/png", false)]
    public void Only_small_pictures_from_the_same_server_are_previewed(string url, int? size, string? type, bool ok) =>
        Assert.Equal(ok, Pictures.CanPreview(Picture(url, size, type)));

    [Fact]
    public async Task A_picture_is_fetched_with_the_login()
    {
        var server = new Server(() => new(HttpStatusCode.OK) { Content = new ByteArrayContent(PictureSizeTests.Png(2, 2)) });

        var bytes = await Pictures.Fetch(new HttpClient(server), Picture("https://mine/file/a.png"), Servers.Login(null, "tk"));

        Assert.Equal(PictureSizeTests.Png(2, 2), bytes);
        Assert.Equal("Bearer tk", server.Request!.Headers.Authorization!.ToString());
    }

    [Fact]
    public async Task A_picture_larger_than_it_claimed_is_dropped()
    {
        var server = new Server(() => new(HttpStatusCode.OK) { Content = new ByteArrayContent(new byte[Pictures.Limit + 1]) });

        Assert.Null(await Pictures.Fetch(new HttpClient(server), Picture("https://mine/file/a.png"), null));
    }
}
