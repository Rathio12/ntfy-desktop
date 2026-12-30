using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace NtfyTray.Core;

public static class Webhook
{
    // How posts appear in chat: ntfy's name and logo, the logo served by this project's site.
    const string Name = "NTFY";
    const string Logo = "https://rathio12.github.io/ntfy-desktop/ntfy-512.png";

    public static bool Wants(int minPriority, NtfyMessage m, Topic? topic) =>
        topic is not { Muted: true } && m.Time >= (topic?.AddedAt ?? 0) && m.Priority >= minPriority;

    /// <summary>The address is a secret and alerts may be too, so plain http only reaches this computer.</summary>
    public static bool IsAllowed(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) &&
        (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback);

    public static string Payload(string url, NtfyMessage m)
    {
        var host = Uri.TryCreate(url, UriKind.Absolute, out var uri) ? uri.Host : "";
        var title = Display.Title(m);
        var body = m.Message ?? "";
        var link = Display.IsWebLink(m.Click) ? m.Click : null;
        var footer = $"{Display.Source(m)}, priority {m.Priority}";
        var text = $"{title}\n{body}\n{footer}{(link is null ? "" : "\n" + link)}";

        var fields = new List<object>
        {
            new { name = "Topic", value = Cut($"`{m.Topic.Replace("`", "")}`", 1024), inline = true },
            new { name = "Priority", value = Level(m.Priority), inline = true },
        };
        if (Uri.TryCreate(m.Server, UriKind.Absolute, out var server))
            fields.Add(new { name = "Server", value = server.Authority, inline = true });

        object payload;
        if (Is(host, "discord.com") || Is(host, "discordapp.com"))
        {
            payload = new
            {
                username = Name,
                avatar_url = Logo,
                // Anyone who knows a topic name can publish, so a message must not be able to ping.
                allowed_mentions = new { parse = Array.Empty<string>() },
                embeds = new[]
                {
                    new
                    {
                        title = Cut(title, 256),
                        description = Cut(Plain(body), 4096),
                        url = link,
                        color = Colour(m.Priority),
                        fields,
                        footer = new { text = "ntfy-desktop", icon_url = Logo },
                        timestamp = DateTimeOffset.FromUnixTimeSeconds(m.Time).UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'"),
                    },
                },
            };
        }
        else if (Is(host, "hooks.slack.com"))
        {
            payload = new
            {
                username = Name,
                icon_url = Logo,
                text = text.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;"),
            };
        }
        else if (Is(host, "webhook.office.com") || Is(host, "logic.azure.com") || Is(host, "powerplatform.com"))
        {
            payload = new
            {
                type = "message",
                attachments = new[]
                {
                    new
                    {
                        contentType = "application/vnd.microsoft.card.adaptive",
                        content = new
                        {
                            type = "AdaptiveCard",
                            version = "1.4",
                            body = new[] { Block(Plain(title), "Bolder"), Block(Plain(body), "Default"), Block(Plain(footer), "Lighter") },
                        },
                    },
                },
            };
        }
        else
        {
            payload = new
            {
                username = Name, avatar_url = Logo,
                topic = m.Topic, title, message = body, priority = m.Priority, tags = m.Tags ?? [],
                click = link, time = m.Time, text, content = text,
            };
        }
        return JsonSerializer.Serialize(payload);
    }

    static string Level(int priority) => priority switch
    {
        <= 1 => "⚪ Min", 2 => "🔵 Low", 3 => "🟢 Default", 4 => "🟠 High", _ => "🔴 Urgent",
    };

    static int Colour(int priority) => priority switch
    {
        <= 2 => 0x354246, 3 => 0x4EBEA6, 4 => 0xE67E22, _ => 0xE74C3C,
    };

    static bool Is(string host, string domain) =>
        host.Equals(domain, StringComparison.OrdinalIgnoreCase) ||
        host.EndsWith("." + domain, StringComparison.OrdinalIgnoreCase);

    /// <summary>Escapes Markdown, so that text cannot hide a link behind other words.</summary>
    static string Plain(string text) => Regex.Replace(text, @"[\\\[\]()*_`]", @"\$0");

    static object Block(string text, string weight) => new { type = "TextBlock", text = Cut(text, 4000), weight, wrap = true };

    static string Cut(string text, int length) => text.Length <= length ? text : text[..(length - 1)] + "…";
}

public sealed class WebhookSender(HttpClient http)
{
    const int Attempts = 4;

    // One at a time keeps messages in order and stays under the services' rate limits.
    readonly SemaphoreSlim turn = new(1);

    public Func<TimeSpan, Task> Delay { get; init; } = Task.Delay;

    public async Task<string?> Send(string url, NtfyMessage message)
    {
        if (!Webhook.IsAllowed(url)) return "Not an https address";
        var payload = Webhook.Payload(url, message);
        await turn.WaitAsync();
        try
        {
            for (var attempt = 1; ; attempt++)
            {
                string error;
                var wait = TimeSpan.FromSeconds(attempt * 2);
                try
                {
                    using var content = new StringContent(payload, Encoding.UTF8, "application/json");
                    using var response = await http.PostAsync(url, content);
                    if (response.IsSuccessStatusCode) return null;
                    error = $"The server answered {(int)response.StatusCode}";
                    var temporary = response.StatusCode == HttpStatusCode.TooManyRequests || (int)response.StatusCode >= 500;
                    if (!temporary) return error;
                    if (response.Headers.RetryAfter?.Delta is { } after && after < TimeSpan.FromMinutes(1)) wait = after;
                }
                catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
                {
                    error = "Could not reach the server";
                }
                if (attempt == Attempts) return error;
                await Delay(wait);
            }
        }
        finally { turn.Release(); }
    }
}

public sealed class Forwarder(HttpClient http)
{
    readonly Dictionary<string, WebhookSender> senders = [];

    public Task<string?> Send(string url, NtfyMessage message)
    {
        if (!senders.TryGetValue(url, out var sender)) senders[url] = sender = new WebhookSender(http);
        return sender.Send(url, message);
    }

    public static NtfyMessage TestAlert(int priority) => AlertRouter.Notice(
        priority >= 5 ? "Test alarm" : "Test alert", "If you can read this, alerts from ntfy-desktop arrive here.", priority);

    public static string Describe(string url, int minPriority)
    {
        var host = Uri.TryCreate(url, UriKind.Absolute, out var uri) ? uri.Host : "unreadable address";
        var end = url.Length >= 4 ? url[^4..] : "";
        var which = minPriority <= 1 ? "all priorities" : minPriority >= 5 ? "priority 5" : $"priority {minPriority} and up";
        return $"{host} …{end}, {which}";
    }
}
