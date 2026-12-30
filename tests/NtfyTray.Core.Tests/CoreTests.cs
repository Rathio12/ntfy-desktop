using System.Xml.Linq;
using NtfyTray.Core;

namespace NtfyTray.Core.Tests;

public class ParsingTests
{
    [Fact]
    public void Parses_a_full_message()
    {
        var m = NtfyMessage.Parse("""
            {"id":"abc","time":1700000000,"event":"message","topic":"t","title":"Hi","message":"Body",
             "priority":5,"tags":["warning"],"click":"https://example.com",
             "attachment":{"name":"a.png","url":"https://ntfy.sh/file/a.png"},
             "actions":[{"action":"view","label":"Open","url":"https://example.org"}]}
            """)!;

        Assert.Equal("abc", m.Id);
        Assert.Equal("t", m.Topic);
        Assert.Equal(5, m.Priority);
        Assert.Equal("https://example.com", m.Click);
        Assert.Equal("a.png", m.Attachment!.Name);
        Assert.Equal("Open", m.Actions![0].Label);
    }

    [Fact]
    public void Missing_priority_means_default() =>
        Assert.Equal(3, NtfyMessage.Parse("""{"id":"a","event":"message","topic":"t"}""")!.Priority);

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("null")]
    public void Garbage_lines_are_ignored(string line) => Assert.Null(NtfyMessage.Parse(line));
}

public class FormattingTests
{
    static NtfyMessage Msg(string? title = null, string[]? tags = null, int priority = 3, string? body = "Body") =>
        new() { Id = "a", Event = "message", Topic = "backups", Title = title, Message = body, Priority = priority, Tags = tags };

    [Fact]
    public void Title_falls_back_to_topic() => Assert.Equal("backups", Display.Title(Msg()));

    [Fact]
    public void Emoji_tags_prefix_the_title() =>
        Assert.Equal("⚠️ Disk", Display.Title(Msg("Disk", ["warning", "server1"])));

    [Fact]
    public void Other_tags_are_listed_separately() =>
        Assert.Equal("server1", Display.PlainTags(Msg(tags: ["warning", "server1"])));

    [Fact]
    public void Toast_escapes_markup_in_messages()
    {
        var xml = XDocument.Parse(Toast.Build(Msg("<a & b>", body: "x < y")));
        var texts = xml.Descendants("text").Select(e => e.Value).ToList();
        Assert.Equal("<a & b>", texts[0]);
        Assert.Equal("x < y", texts[1]);
    }

    [Fact]
    public void Toast_drops_characters_xml_cannot_hold() =>
        XDocument.Parse(Toast.Build(Msg(body: "a\u0001b\uD800")));

    [Fact]
    public void Web_click_url_opens_directly()
    {
        var m = Msg();
        m.Click = "https://example.com/x";
        var root = XDocument.Parse(Toast.Build(m)).Root!;
        Assert.Equal("protocol", root.Attribute("activationType")!.Value);
        Assert.Equal("https://example.com/x", root.Attribute("launch")!.Value);
    }

    [Theory]
    [InlineData("file:///c:/windows/system32/calc.exe")]
    [InlineData("ms-msdt:/id x")]
    [InlineData(@"\\evil\share\x.exe")]
    public void Unsafe_links_are_never_made_clickable(string url)
    {
        var m = Msg();
        m.Click = url;
        m.Actions = [new() { Action = "view", Label = "Go", Url = url }];
        Assert.DoesNotContain("protocol", Toast.Build(m));
    }

    [Fact]
    public void View_actions_become_buttons()
    {
        var m = Msg();
        m.Actions = [new() { Action = "view", Label = "Open", Url = "https://example.org" },
                     new() { Action = "http", Label = "Skip", Url = "https://example.org" }];
        var action = Assert.Single(XDocument.Parse(Toast.Build(m)).Descendants("action"));
        Assert.Equal("Open", action.Attribute("content")!.Value);
    }

    [Fact]
    public void Max_priority_stays_on_screen() =>
        Assert.Contains("scenario=\"reminder\"", Toast.Build(Msg(priority: 5)));

    [Fact]
    public void Low_priority_is_silent() =>
        Assert.Contains("silent=\"true\"", Toast.Build(Msg(priority: 2)));
}

public class FeedTests
{
    static NtfyMessage At(string id, long time, string topic = "t") =>
        new() { Id = id, Time = time, Event = "message", Topic = topic };

    [Fact]
    public void Each_message_is_accepted_once()
    {
        var feed = new Feed();
        Assert.True(feed.Add(At("a", 10)));
        Assert.False(feed.Add(At("a", 10)));
        Assert.Single(feed.Messages);
    }

    [Fact]
    public void Resumes_from_the_newest_message()
    {
        var feed = new Feed();
        feed.Add(At("a", 20));
        feed.Add(At("b", 10));
        Assert.Equal("https://ntfy.sh/x,y/json?since=20", feed.StreamUrl("https://ntfy.sh/", ["x", "y"]));
    }

    [Fact]
    public void First_connection_asks_for_no_backlog() =>
        Assert.Equal("https://ntfy.sh/x/json", new Feed().StreamUrl("https://ntfy.sh", ["x"]));

    [Fact]
    public void Server_open_event_sets_the_starting_point()
    {
        var feed = new Feed();
        feed.Opened(500, "https://ntfy.sh");
        feed.Opened(900, "https://ntfy.sh");
        Assert.Equal(500, feed.Since);
    }

    [Fact]
    public void History_is_capped_and_newest_first()
    {
        var feed = new Feed();
        for (var i = 0; i < Feed.Limit + 5; i++) feed.Add(At($"{i}", i));
        Assert.Equal(Feed.Limit, feed.Messages.Count);
        Assert.Equal($"{Feed.Limit + 4}", feed.Messages[0].Id);
    }

    [Theory]
    [InlineData("my_topic-1", true)]
    [InlineData("", false)]
    [InlineData("a/b", false)]
    [InlineData("a,b", false)]
    [InlineData("a?since=all", false)]
    public void Topic_names_are_validated(string name, bool ok) => Assert.Equal(ok, Feed.IsValidTopic(name));
}
