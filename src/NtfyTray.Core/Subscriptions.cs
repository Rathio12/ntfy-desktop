using System.Net.Http.Headers;

namespace NtfyTray.Core;

/// <summary>The topics wanted from one server.</summary>
public sealed record Subscription(string Server, string[] Topics, AuthenticationHeaderValue? Login);

/// <summary>
/// One <see cref="Listener"/> for each server, reported as if they were one.
/// Use it from the UI thread and its events are raised there.
/// </summary>
public sealed class Subscriptions(HttpClient http, Feed feed, Func<IReadOnlyList<Subscription>> config)
{
    sealed class Connection
    {
        public required Listener Listener;
        public readonly CancellationTokenSource Stop = new();
        public string Status = "Connecting…";
    }

    readonly Dictionary<string, Connection> connections = [];

    public event Action<NtfyMessage, bool>? Received;
    public event Action<string>? StatusChanged;
    /// <summary>Some server is about to be connected to.</summary>
    public event Action? Connecting;
    public event Action<string, long>? Opened;
    public event Action<string, IReadOnlyList<string>>? Refused;
    public event Action<Exception>? Failed;

    /// <summary>Connects to what the settings ask for now, and drops the rest.</summary>
    public void Restart()
    {
        var wanted = config().Where(s => s.Topics.Length > 0).Select(s => s.Server).ToHashSet();
        foreach (var server in connections.Keys.Where(k => !wanted.Contains(k)).ToArray()) Drop(server);
        foreach (var server in wanted)
        {
            if (connections.TryGetValue(server, out var existing)) existing.Listener.Restart();
            else Add(server);
        }
        Report();
    }

    public void Stop()
    {
        foreach (var server in connections.Keys.ToArray()) Drop(server);
    }

    void Drop(string server)
    {
        connections.Remove(server, out var connection);
        connection!.Stop.Cancel();
    }

    void Add(string server)
    {
        var listener = new Listener(http, feed, () =>
        {
            var now = config().FirstOrDefault(s => s.Server == server);
            return (server, now?.Topics ?? [], now?.Login);
        });
        var connection = new Connection { Listener = listener };
        listener.Received += (message, missed) => Received?.Invoke(message, missed);
        listener.Opened += time => Opened?.Invoke(server, time);
        listener.Refused += topics => Refused?.Invoke(server, topics);
        listener.Failed += e => Failed?.Invoke(e);
        listener.StatusChanged += text =>
        {
            if (connection.Stop.IsCancellationRequested) return;
            connection.Status = text;
            if (text == "Connecting…") Connecting?.Invoke();
            Report();
        };
        connections[server] = connection;
        Run(connection);
    }

    async void Run(Connection connection)
    {
        try { await connection.Listener.RunAsync(connection.Stop.Token); }
        catch (Exception e) { Failed?.Invoke(e); }
    }

    /// <summary>"Connected" only when every server is; otherwise what is wrong, and where.</summary>
    void Report()
    {
        var all = connections.ToArray();
        if (all.Length == 0) { StatusChanged?.Invoke("No topics yet"); return; }
        if (all.Length == 1) { StatusChanged?.Invoke(all[0].Value.Status); return; }

        static string Host(string server) => server[(server.IndexOf("//", StringComparison.Ordinal) + 2)..];
        var wrong = all.Where(c => !c.Value.Status.StartsWith("Connected") && c.Value.Status != "Connecting…").ToArray();
        if (wrong.Length > 0)
        {
            StatusChanged?.Invoke(string.Join("; ", wrong.Select(c => $"{Host(c.Key)}: {c.Value.Status}")));
        }
        else if (all.Any(c => c.Value.Status == "Connecting…")) StatusChanged?.Invoke("Connecting…");
        else
        {
            var notes = all.Where(c => c.Value.Status != "Connected").Select(c => $"{Host(c.Key)}: {c.Value.Status}");
            StatusChanged?.Invoke(string.Join("; ", notes.Prepend("Connected")));
        }
    }
}
