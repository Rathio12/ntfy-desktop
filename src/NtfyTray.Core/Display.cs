using System.Text.Json;

namespace NtfyTray.Core;

/// <summary>Text shown to the user, following the mobile apps: emoji tags go before the title.</summary>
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

    /// <summary>The topic, and its server when that is not ntfy.sh.</summary>
    public static string Source(NtfyMessage m) => m.Server is null or Servers.Default
        ? m.Topic
        : $"{m.Topic} on {m.Server[(m.Server.IndexOf("//", StringComparison.Ordinal) + 2)..]}";

    public static string PlainTags(NtfyMessage m) =>
        string.Join(", ", (m.Tags ?? []).Where(t => !Emojis.ContainsKey(t)));

    /// <summary>
    /// Anyone who knows a topic name can publish to it, so only web links are ever opened.
    /// </summary>
    public static bool IsWebLink(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) &&
        (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
}
