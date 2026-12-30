namespace NtfyTray.Core;

/// <summary>Decides what a received message does on screen.</summary>
public sealed class AlertRouter
{
    readonly CatchUp catchUp = new();

    public void NewConnection() => catchUp.Reset();

    public CatchUpAction Route(NtfyMessage message, bool sentWhileAway, Topic? topic, bool paused)
    {
        if (paused || topic is { Muted: true } || message.Time < (topic?.AddedAt ?? 0)) return CatchUpAction.Skip;
        return sentWhileAway ? catchUp.Next(message.Priority) : CatchUpAction.Show;
    }

    public static NtfyMessage Summary() => Notice("More messages arrived while you were away",
        "Open the app to see them all.", 3);

    /// <summary>A card from the app itself rather than from a topic.</summary>
    public static NtfyMessage Notice(string title, string text, int priority) => new()
    {
        Id = Guid.NewGuid().ToString("N"),
        Time = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
        Event = "message",
        Topic = "ntfy",
        Title = title,
        Message = text,
        Priority = priority,
    };
}
