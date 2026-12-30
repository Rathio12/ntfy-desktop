namespace NtfyTray.Core;

public sealed class Topic
{
    public string Name { get; set; } = "";
    public string? Server { get; set; }
    public bool Muted { get; set; }
    public bool IsNew { get; set; }
    public long AddedAt { get; set; }

    public static bool Adopt(IEnumerable<Topic> topics, string? defaultServer)
    {
        var server = Servers.Saved(defaultServer);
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

    public bool Connected(long serverTime)
    {
        if (!IsNew) return false;
        IsNew = false;
        AddedAt = serverTime - 30; // Sent while the connection was being made.
        return true;
    }
}
