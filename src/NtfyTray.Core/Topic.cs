namespace NtfyTray.Core;

public sealed class Topic
{
    public string Name { get; set; } = "";
    /// <summary>Messages are kept in the history but raise no popup or sound.</summary>
    public bool Muted { get; set; }
    /// <summary>Added since the last successful connection.</summary>
    public bool IsNew { get; set; }
    /// <summary>Server time from which this topic alerts; older cached messages only go to history.</summary>
    public long AddedAt { get; set; }

    /// <summary>True if this connection was the topic's first, so the settings need saving.</summary>
    public bool Connected(long serverTime)
    {
        if (!IsNew) return false;
        IsNew = false;
        AddedAt = serverTime - 30; // Sent while the connection was being made.
        return true;
    }
}
