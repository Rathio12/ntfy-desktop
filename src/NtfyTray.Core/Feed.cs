using System.Text.RegularExpressions;

namespace NtfyTray.Core;

/// <summary>Received messages plus the point to resume from after being offline.</summary>
public sealed partial class Feed
{
    public const int Limit = 500;

    /// <summary>Newest first.</summary>
    public List<NtfyMessage> Messages { get; set; } = [];

    /// <summary>Server time (Unix seconds) to replay from; 0 before the first connection.</summary>
    public long Since { get; set; }

    /// <summary>Ids already received. Kept when the history is cleared.</summary>
    public List<string> Seen { get; set; } = [];

    public bool Add(NtfyMessage m)
    {
        // since= is inclusive, so every reconnect repeats the newest message.
        if (Seen.Contains(m.Id) || Messages.Any(x => x.Id == m.Id)) return false;
        Seen.Add(m.Id);
        if (Seen.Count > Limit * 2) Seen.RemoveRange(0, Seen.Count - Limit * 2);
        Messages.Insert(0, m);
        if (Messages.Count > Limit) Messages.RemoveRange(Limit, Messages.Count - Limit);
        Since = Math.Max(Since, m.Time);
        return true;
    }

    public void Clear()
    {
        // History saved by an older version has no Seen list.
        Seen.AddRange(Messages.Select(m => m.Id).Except(Seen));
        Messages.Clear();
    }

    public void Opened(long serverTime)
    {
        if (Since == 0) Since = serverTime;
    }

    public string StreamUrl(string server, IEnumerable<string> topics)
    {
        var url = $"{server.TrimEnd('/')}/{string.Join(",", topics)}/json";
        return Since > 0 ? $"{url}?since={Since}" : url;
    }

    public static bool IsValidTopic(string name) => TopicName().IsMatch(name);

    [GeneratedRegex(@"^[-_A-Za-z0-9]{1,64}\z")]
    private static partial Regex TopicName();
}
