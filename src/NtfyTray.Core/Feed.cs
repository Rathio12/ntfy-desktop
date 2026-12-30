using System.Text.RegularExpressions;

namespace NtfyTray.Core;

public sealed partial class Feed
{
    public const int Limit = 500;

    public List<NtfyMessage> Messages { get; set; } = [];

    public long Since { get; set; }

    /// <summary>Server time to replay from, for each server, as their clocks may differ.</summary>
    public Dictionary<string, long> Cursors { get; set; } = [];

    public List<string> Seen { get; set; } = [];

    public bool Add(NtfyMessage m, string? server = null)
    {
        // since= is inclusive, so every reconnect repeats the newest message.
        // Ids are only unique on the server that made them.
        var key = server is null ? m.Id : Key(server, m.Id);
        if (Seen.Contains(key) || Messages.Any(x => x.Id == m.Id && x.Server == m.Server)) return false;
        Seen.Add(key);
        if (Seen.Count > Limit * 2) Seen.RemoveRange(0, Seen.Count - Limit * 2);
        Messages.Insert(0, m);
        if (Messages.Count > Limit) Messages.RemoveRange(Limit, Messages.Count - Limit);
        if (server is not null) Cursors[server] = Math.Max(From(server), m.Time);
        Since = Math.Max(Since, m.Time);
        return true;
    }

    public void Clear()
    {
        // History saved by an older version has no Seen list.
        Seen.AddRange(Messages.Select(m => m.Server is null ? m.Id : Key(m.Server, m.Id)).Except(Seen));
        Messages.Clear();
    }

    public void Adopt(string server)
    {
        if (Cursors.Count > 0 || Since == 0) return;
        Cursors[server] = Since;
        Seen = Seen.Concat(Messages.Select(m => m.Id)).Distinct().Select(id => Key(server, id)).ToList();
        foreach (var message in Messages) message.Server ??= server;
    }

    static string Key(string server, string id) => $"{server} {id}";

    public void Opened(long serverTime, string server)
    {
        if (From(server) == 0) Cursors[server] = serverTime;
        else Cursors.TryAdd(server, From(server)); // Carries over history from before.
        if (Since == 0) Since = serverTime;
    }

    // History saved before there were several servers has only Since.
    long From(string server) => Cursors.TryGetValue(server, out var at) ? at : Cursors.Count == 0 ? Since : 0;

    public string StreamUrl(string server, IEnumerable<string> topics)
    {
        var url = $"{server.TrimEnd('/')}/{string.Join(",", topics)}/json";
        var since = From(server);
        return since > 0 ? $"{url}?since={since}" : url;
    }

    public static bool IsValidTopic(string name) => TopicName().IsMatch(name);

    [GeneratedRegex(@"^[-_A-Za-z0-9]{1,64}\z")]
    private static partial Regex TopicName();
}
