namespace NtfyTray.Core;

public sealed class Topic
{
    public string Name { get; set; } = "";
    /// <summary>The server it is on. Null only in settings from before servers could be chosen.</summary>
    public string? Server { get; set; }
    /// <summary>Messages are kept in the history but raise no popup or sound.</summary>
    public bool Muted { get; set; }
    /// <summary>Added since the last successful connection.</summary>
    public bool IsNew { get; set; }
    /// <summary>Server time from which this topic alerts; older cached messages only go to history.</summary>
    public long AddedAt { get; set; }

    /// <summary>Puts topics saved without a server on the default one. True if any changed.</summary>
    public static bool Adopt(IEnumerable<Topic> topics, string? defaultServer)
    {
        var server = Servers.Normalize(defaultServer) ?? Servers.Default;
        var changed = false;
        foreach (var topic in topics.Where(t => string.IsNullOrEmpty(t.Server)))
        {
            topic.Server = server;
            changed = true;
        }
        return changed;
    }

    public static Topic? Find(IEnumerable<Topic> topics, NtfyMessage message) =>
        topics.FirstOrDefault(t => t.Name == message.Topic && t.Server == message.Server);

    /// <summary>True if this connection was the topic's first, so the settings need saving.</summary>
    public bool Connected(long serverTime)
    {
        if (!IsNew) return false;
        IsNew = false;
        AddedAt = serverTime - 30; // Sent while the connection was being made.
        return true;
    }
}
