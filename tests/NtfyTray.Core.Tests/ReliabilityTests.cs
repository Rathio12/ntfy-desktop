using System.Net;
using System.Xml.Linq;
using NtfyTray.Core;

namespace NtfyTray.Core.Tests;

public class ReliabilityTests
{
    sealed class Server(Func<HttpRequestMessage, int, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public List<string> Urls { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Urls.Add(request.RequestUri!.PathAndQuery);
            return Task.FromResult(respond(request, Urls.Count));
        }
    }

    static HttpResponseMessage Lines(params string[] lines) =>
        new(HttpStatusCode.OK) { Content = new StringContent(string.Join("\n", lines) + "\n") };

    const string Open = """{"id":"o","time":100,"event":"open","topic":"t"}""";
    static string Message(string id, int time) => $$"""{"id":"{{id}}","time":{{time}},"event":"message","topic":"t"}""";

    static (Listener Listener, CancellationTokenSource Stop) Make(Server server, int waits, string[] topics, Feed? feed = null)
    {
        var stop = new CancellationTokenSource();
        var count = 0;
        var listener = new Listener(new HttpClient(server), feed ?? new Feed(), () => ("https://ntfy.sh", topics, null))
        {
            Delay = (_, _) =>
            {
                if (++count >= waits) stop.Cancel();
                return Task.CompletedTask;
            },
        };
        return (listener, stop);
    }

    [Fact]
    public async Task A_failing_alert_handler_does_not_stop_later_alerts()
    {
        var (listener, stop) = Make(new Server((_, _) => Lines(Open, Message("a", 110), Message("b", 111))), 1, ["t"]);
        var seen = new List<string>();
        var failures = 0;
        listener.Received += (m, _) =>
        {
            seen.Add(m.Id);
            throw new UnauthorizedAccessException("history is locked");
        };
        listener.Failed += _ => failures++;

        await listener.RunAsync(stop.Token).WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(["a", "b"], seen);
        Assert.Equal(2, failures);
    }

    [Fact]
    public async Task An_unexpected_error_is_retried()
    {
        var server = new Server((_, n) => n == 1 ? throw new NotSupportedException("surprise") : Lines(Open));
        var (listener, stop) = Make(server, 2, ["t"]);

        await listener.RunAsync(stop.Token).WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(2, server.Urls.Count);
    }

    [Fact]
    public async Task A_refused_topic_is_left_out_so_the_others_keep_working()
    {
        var server = new Server((request, _) =>
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path == "/locked/auth" || path.Contains("locked,") || path.Contains(",locked"))
                return new(HttpStatusCode.Forbidden);
            return path.EndsWith("/auth") ? new(HttpStatusCode.OK) : Lines(Open, Message("a", 110));
        });
        var (listener, stop) = Make(server, 2, ["t", "locked"]);
        var got = new List<string>();
        var refused = new List<string>();
        var status = new List<string>();
        listener.Received += (m, _) => got.Add(m.Id);
        listener.Refused += topics => refused.AddRange(topics);
        listener.StatusChanged += status.Add;

        await listener.RunAsync(stop.Token).WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(["a"], got);
        Assert.Equal(["locked"], refused);
        Assert.Contains("/t/json", server.Urls);
        Assert.Contains("Connected. No access to: locked", status);
    }

    [Fact]
    public async Task The_server_time_of_each_connection_is_announced()
    {
        var (listener, stop) = Make(new Server((_, _) => Lines(Open)), 1, ["t"]);
        var times = new List<long>();
        listener.Opened += times.Add;

        await listener.RunAsync(stop.Token).WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal([100L], times);
    }

    static NtfyMessage At(string id, int priority = 3, long time = 100, string topic = "t") =>
        new() { Id = id, Priority = priority, Time = time, Event = "message", Topic = topic };

    [Fact]
    public void Clearing_history_does_not_bring_old_alerts_back()
    {
        var feed = new Feed();
        feed.Add(At("a"));
        feed.Clear();

        Assert.False(feed.Add(At("a")));
        Assert.Empty(feed.Messages);
    }

    static PopupStack<NtfyMessage> Stack(int capacity) => new() { Capacity = capacity, Rank = m => Math.Max(0, m.Priority - 3) };
    static string[] Ids(IEnumerable<NtfyMessage> items) => items.Select(m => m.Id).ToArray();

    [Fact]
    public void An_urgent_popup_takes_the_place_of_an_ordinary_one()
    {
        var stack = Stack(2);
        stack.Push(At("a"));
        stack.Push(At("b"));
        stack.Push(At("alarm", 5));

        Assert.Equal(["b", "alarm"], Ids(stack.Visible));
        Assert.Equal(1, stack.Waiting);

        stack.Remove(stack.Visible[1]);
        Assert.Equal(["b", "a"], Ids(stack.Visible));
    }

    [Fact]
    public void A_smaller_screen_keeps_the_urgent_popup_and_a_bigger_one_brings_the_rest_back()
    {
        var stack = Stack(3);
        stack.Push(At("alarm", 5));
        stack.Push(At("a"));
        stack.Push(At("b"));

        stack.Capacity = 1;
        Assert.Equal(["alarm"], Ids(stack.Visible));
        Assert.Equal(2, stack.Waiting);

        stack.Capacity = 3;
        Assert.Equal(["alarm", "a", "b"], Ids(stack.Visible));
    }

    [Fact]
    public void Missed_minimum_priority_messages_use_no_catch_up_slots()
    {
        var catchUp = new CatchUp();
        for (var i = 0; i < CatchUp.Limit * 2; i++) Assert.Equal(CatchUpAction.Skip, catchUp.Next(1));
        Assert.Equal(CatchUpAction.Show, catchUp.Next(3));
    }

    [Fact]
    public void Muted_and_paused_topics_stay_quiet()
    {
        var router = new AlertRouter();
        Assert.Equal(CatchUpAction.Skip, router.Route(At("a", 5), false, new Topic { Name = "t", Muted = true }, paused: false));
        Assert.Equal(CatchUpAction.Skip, router.Route(At("a", 5), false, new Topic { Name = "t" }, paused: true));
        Assert.Equal(CatchUpAction.Show, router.Route(At("a", 5), false, new Topic { Name = "t" }, paused: false));
    }

    [Fact]
    public void A_new_topic_does_not_pop_up_its_old_backlog()
    {
        var topic = new Topic { Name = "t", IsNew = true };
        Assert.True(topic.Connected(1000));
        Assert.False(topic.Connected(2000));
        var router = new AlertRouter();

        Assert.Equal(CatchUpAction.Skip, router.Route(At("old", 5, 500), true, topic, false));
        Assert.Equal(CatchUpAction.Show, router.Route(At("new", 3, 1500), true, topic, false));
    }

    [Fact]
    public void The_app_sounds_the_priority_5_alarm_so_the_windows_notification_is_silent() =>
        Assert.Contains("silent=\"true\"", Toast.Build(At("a", 5)));

    [Fact]
    public void Mac_login_item_starts_hidden_and_escapes_the_path()
    {
        var xml = XDocument.Parse(LaunchAgent.Plist("/Applications/A & B.app/Contents/MacOS/NtfyTray"));
        var values = xml.Descendants("string").Select(e => e.Value).ToList();

        Assert.Contains("/Applications/A & B.app/Contents/MacOS/NtfyTray", values);
        Assert.Contains("--background", values);
        Assert.NotNull(xml.Descendants("true").FirstOrDefault());
    }
}
