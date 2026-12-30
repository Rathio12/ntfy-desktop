using System.Net;
using System.Net.Http.Headers;

namespace NtfyTray.Core;

/// <summary>
/// Holds one streaming connection to the server and reconnects whenever it drops.
/// Start it on the UI thread and its events are raised there.
/// </summary>
public sealed class Listener(HttpClient http, Feed feed, Func<(string Server, string[] Topics, AuthenticationHeaderValue? Login)> config)
{
    // ntfy sends a keepalive every 45 s, so this much silence means the connection is dead.
    static readonly TimeSpan IdleTimeout = TimeSpan.FromSeconds(100);

    CancellationTokenSource? connection;
    // Topics the server will not let us read, left out until the settings change.
    readonly HashSet<string> refused = [];

    /// <summary>The message, and whether it was sent while we were not connected.</summary>
    public event Action<NtfyMessage, bool>? Received;
    public event Action<string>? StatusChanged;
    /// <summary>The server's clock, each time a connection is established.</summary>
    public event Action<long>? Opened;
    public event Action<IReadOnlyList<string>>? Refused;
    /// <summary>Something unexpected went wrong; the listener carries on.</summary>
    public event Action<Exception>? Failed;

    public Func<TimeSpan, CancellationToken, Task> Delay { get; init; } = Task.Delay;

    /// <summary>Drops the current connection so a new one is made with the latest settings.</summary>
    public void Restart()
    {
        refused.Clear();
        connection?.Cancel();
    }

    public async Task RunAsync(CancellationToken stop)
    {
        var wait = 2;
        while (!stop.IsCancellationRequested)
        {
            using var current = CancellationTokenSource.CreateLinkedTokenSource(stop);
            connection = current;
            var status = "Reconnecting…";
            try
            {
                var (server, all, login) = config();
                var topics = all.Where(t => !refused.Contains(t)).ToArray();
                if (all.Length > 0 && topics.Length == 0) refused.Clear(); // Nothing left, so try them all again.
                if (topics.Length == 0) topics = all;
                if (topics.Length == 0)
                {
                    StatusChanged?.Invoke("No topics yet");
                    await Task.Delay(Timeout.Infinite, current.Token);
                }

                StatusChanged?.Invoke("Connecting…");
                using var request = Request(feed.StreamUrl(server, topics), login);

                using var response = await http.SendAsync(
                    request, HttpCompletionOption.ResponseHeadersRead, current.Token);
                if (response.IsSuccessStatusCode)
                {
                    await Read(server, topics, response, current);
                    wait = 2;
                }
                else if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden &&
                    topics.Length > 1 && await FindRefused(server, topics, login, current.Token))
                {
                    wait = 0; // Connect again at once, without them.
                }
                else
                {
                    if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                    {
                        Refused?.Invoke(topics);
                    }
                    status = response.StatusCode switch
                    {
                        HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden =>
                            "Refused: check the login or access token",
                        HttpStatusCode.TooManyRequests => "Server rate limit reached, waiting",
                        var code => $"Server error {(int)code}, retrying",
                    };
                    if (response.StatusCode != HttpStatusCode.ServiceUnavailable) wait = Math.Max(wait, 30);
                }
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested)
            {
                break;
            }
            catch (OperationCanceledException)
            {
                // Restart() reconnects at once; a silent connection goes through the normal wait.
                if (current.IsCancellationRequested) wait = 0;
            }
            catch (Exception e)
            {
                // Whatever it was, giving up would mean no more alerts.
                status = "Offline, retrying";
                if (e is not (HttpRequestException or IOException)) Failed?.Invoke(e);
            }

            if (wait > 0) StatusChanged?.Invoke(status);
            try { await Delay(TimeSpan.FromSeconds(wait), current.Token); }
            catch (OperationCanceledException)
            {
                if (stop.IsCancellationRequested) break;
                wait = 0; // Restart() was called during the wait.
            }
            finally { connection = null; }
            wait = Math.Clamp(wait * 2, 2, 60);
        }
    }

    static HttpRequestMessage Request(string url, AuthenticationHeaderValue? login)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Authorization = login;
        return request;
    }

    /// <summary>One refused topic fails the whole subscription, so ask about each.</summary>
    async Task<bool> FindRefused(string server, string[] topics, AuthenticationHeaderValue? login, CancellationToken ct)
    {
        var found = new List<string>();
        foreach (var topic in topics)
        {
            using var request = Request($"{server.TrimEnd('/')}/{topic}/auth", login);
            using var response = await http.SendAsync(request, ct);
            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden) found.Add(topic);
        }
        if (found.Count == 0 || found.Count == topics.Length) return false;
        refused.UnionWith(found);
        Refused?.Invoke(found);
        return true;
    }

    async Task Read(string server, string[] topics, HttpResponseMessage response, CancellationTokenSource current)
    {
        using var reader = new StreamReader(await response.Content.ReadAsStreamAsync(current.Token));
        long openedAt = 0;
        while (true)
        {
            using var idle = CancellationTokenSource.CreateLinkedTokenSource(current.Token);
            idle.CancelAfter(IdleTimeout);
            var line = await reader.ReadLineAsync(idle.Token);
            if (line is null) return;

            var message = NtfyMessage.Parse(line);
            if (message?.Event == "open")
            {
                openedAt = message.Time;
                feed.Opened(openedAt, server);
                Safely(() => Opened?.Invoke(openedAt));
                StatusChanged?.Invoke(refused.Count == 0
                    ? "Connected"
                    : $"Connected. No access to: {string.Join(", ", refused)}");
            }
            else if (message?.Event == "message")
            {
                // A server only speaks for the topics asked of it.
                if (!topics.Contains(message.Topic)) continue;
                message.Server = server; // Where it came from; never taken from the server's own words.
                if (!feed.Add(message, server)) continue;
                var missed = message.Time < openedAt;
                Safely(() => Received?.Invoke(message, missed));
            }
        }
    }

    /// <summary>A popup or disk error in a handler must not drop the connection or later alerts.</summary>
    void Safely(Action handler)
    {
        try { handler(); }
        catch (Exception e) { Failed?.Invoke(e); }
    }
}
