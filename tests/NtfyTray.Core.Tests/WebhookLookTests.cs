using System.Text.Json;
using NtfyTray.Core;

namespace NtfyTray.Core.Tests;

public class WebhookLookTests
{
    const string Logo = "https://rathio12.github.io/ntfy-desktop/ntfy-512.png";

    static JsonElement Body(string url, int priority = 4) => JsonDocument.Parse(Webhook.Payload(url, new NtfyMessage
    {
        Time = 1798611000, Topic = "backups", Title = "Disk full", Message = "3% left", Priority = priority,
    })).RootElement;

    [Theory]
    [InlineData("https://discord.com/api/webhooks/1/x", "avatar_url")]
    [InlineData("https://hooks.slack.com/services/x", "icon_url")]
    [InlineData("https://example.com/hook", "avatar_url")]
    public void Posts_appear_as_NTFY_with_its_logo(string url, string picture)
    {
        var body = Body(url);

        Assert.Equal("NTFY", body.GetProperty("username").GetString());
        Assert.Equal(Logo, body.GetProperty(picture).GetString());
    }

    [Fact]
    public void The_discord_embed_shows_topic_priority_and_time()
    {
        var embed = Body("https://discord.com/api/webhooks/1/x").GetProperty("embeds")[0];

        var fields = embed.GetProperty("fields").EnumerateArray()
            .ToDictionary(f => f.GetProperty("name").GetString()!, f => f.GetProperty("value").GetString());
        Assert.Equal("`backups`", fields["Topic"]);
        Assert.Equal("🟠 High", fields["Priority"]);
        Assert.Equal("2026-12-30T06:10:00Z", embed.GetProperty("timestamp").GetString());
        Assert.Equal("ntfy-desktop", embed.GetProperty("footer").GetProperty("text").GetString());
    }

    [Theory]
    [InlineData(1, "⚪ Min")]
    [InlineData(2, "🔵 Low")]
    [InlineData(3, "🟢 Default")]
    [InlineData(5, "🔴 Urgent")]
    public void Priorities_are_named(int priority, string name) => Assert.Contains(
        Body("https://discord.com/api/webhooks/1/x", priority).GetProperty("embeds")[0].GetProperty("fields").EnumerateArray(),
        f => f.GetProperty("value").GetString() == name);

    [Theory]
    [InlineData("https://ntfy.sh", "ntfy.sh")]
    [InlineData("https://alerts.example.com:8443", "alerts.example.com:8443")]
    public void The_discord_embed_names_the_server_the_alert_came_from(string server, string shown)
    {
        var body = Webhook.Payload("https://discord.com/api/webhooks/1/x", new NtfyMessage { Topic = "backups", Server = server });

        var fields = JsonDocument.Parse(body).RootElement.GetProperty("embeds")[0].GetProperty("fields");
        Assert.Contains(fields.EnumerateArray(), f =>
            f.GetProperty("name").GetString() == "Server" && f.GetProperty("value").GetString() == shown);
    }

    [Fact]
    public void An_alert_from_no_server_has_no_server_field() => Assert.DoesNotContain(
        Body("https://discord.com/api/webhooks/1/x").GetProperty("embeds")[0].GetProperty("fields").EnumerateArray(),
        f => f.GetProperty("name").GetString() == "Server");

    [Theory]
    [InlineData("https://discord.com/api/webhooks/1/x")]
    [InlineData("https://hooks.slack.com/services/x")]
    [InlineData("https://x.webhook.office.com/hook")]
    [InlineData("https://example.com/hook")]
    public void A_password_in_a_server_address_is_never_posted(string url)
    {
        var body = Webhook.Payload(url, new NtfyMessage { Topic = "backups", Server = "https://me:hunter2@alerts.example.com/ntfy?auth=s3cret" });

        Assert.DoesNotContain("hunter2", body);
        Assert.DoesNotContain("s3cret", body);
        Assert.Contains("alerts.example.com", body);
    }
}
