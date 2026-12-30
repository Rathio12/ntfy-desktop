using System.Text.Json;

namespace NtfyTray.Core;

public static class Display
{
    static readonly Dictionary<string, string> Emojis = Load();

    static Dictionary<string, string> Load()
    {
        using var stream = typeof(Display).Assembly.GetManifestResourceStream("emojis.json")!;
        return JsonSerializer.Deserialize<Dictionary<string, string>>(stream)!;
    }

    public static string Title(NtfyMessage m)
    {
        var title = string.IsNullOrWhiteSpace(m.Title) ? m.Topic : m.Title;
        var emojis = string.Concat((m.Tags ?? []).Select(t => Emojis.GetValueOrDefault(t, "")));
        return emojis.Length == 0 ? title : $"{emojis} {title}";
    }

    // Only host and path: an address can carry a password, and this text is posted to webhooks.
    public static string Source(NtfyMessage m) =>
        m.Server is null or Servers.Default || !Uri.TryCreate(m.Server, UriKind.Absolute, out var url)
            ? m.Topic
            : $"{m.Topic} on {url.Authority}{url.AbsolutePath.TrimEnd('/')}";

    public static string PlainTags(NtfyMessage m) =>
        string.Join(", ", (m.Tags ?? []).Where(t => !Emojis.ContainsKey(t)));

    /// <summary>
    /// Anyone who knows a topic name can publish to it, so only web links are ever opened.
    /// </summary>
    public static bool IsWebLink(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) &&
        (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
}
