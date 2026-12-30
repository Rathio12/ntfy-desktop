using System.Text.Json;
using System.Text.Json.Serialization;

namespace NtfyTray.Core;

/// <summary>One line of an ntfy JSON stream (https://docs.ntfy.sh/subscribe/api/).</summary>
public sealed class NtfyMessage
{
    public string Id { get; set; } = "";
    public long Time { get; set; }
    public string Event { get; set; } = "";
    public string Topic { get; set; } = "";
    /// <summary>The server it came from; null for the app's own notices.</summary>
    public string? Server { get; set; }
    public string? Title { get; set; }
    public string? Message { get; set; }
    public int Priority { get; set; } = 3;
    public string[]? Tags { get; set; }
    public string? Click { get; set; }
    public NtfyAttachment? Attachment { get; set; }
    public List<NtfyAction>? Actions { get; set; }

    static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>Returns null for anything that is not a JSON object.</summary>
    public static NtfyMessage? Parse(string line)
    {
        try { return JsonSerializer.Deserialize<NtfyMessage>(line, Options); }
        catch (JsonException) { return null; }
    }
}

public sealed class NtfyAttachment
{
    public string? Name { get; set; }
    public string? Url { get; set; }
    public string? Type { get; set; }
    public long? Size { get; set; }
}

public sealed class NtfyAction
{
    public string? Action { get; set; }
    public string? Label { get; set; }
    public string? Url { get; set; }
    public string? Method { get; set; }
    public Dictionary<string, string>? Headers { get; set; }
    public string? Body { get; set; }
    public bool Clear { get; set; }
}
