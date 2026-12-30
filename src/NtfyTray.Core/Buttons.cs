using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace NtfyTray.Core;

/// <summary>A button under a message: opens a page, or with a request set, calls a web address.</summary>
public sealed record MessageButton(string Label, string Url, NtfyAction? Request = null, bool Clear = true)
{
    public bool IsRequest => Request is not null;
}

/// <summary>
/// Anyone who knows a topic name can publish to it. Nothing here runs without a click, only web
/// addresses are accepted, and your own login is never sent along.
/// </summary>
public static class Buttons
{
    public static List<MessageButton> For(NtfyMessage m)
    {
        var buttons = new List<MessageButton>();
        foreach (var action in m.Actions ?? [])
        {
            if (!Display.IsWebLink(action.Url)) continue;
            var label = !string.IsNullOrWhiteSpace(action.Label) ? action.Label
                : action.Action == "http" ? "Send request" : "Open link";
            if (action.Action == "view") buttons.Add(new(label, action.Url!));
            else if (action.Action == "http") buttons.Add(new(label, action.Url!, action, action.Clear));
        }
        if (Display.IsWebLink(m.Click) && buttons.All(b => b.Url != m.Click)) buttons.Add(new("Open link", m.Click!));
        if (Display.IsWebLink(m.Attachment?.Url)) buttons.Add(new("Open file", m.Attachment!.Url!));
        return buttons;
    }

    /// <summary>
    /// True for this computer and its networks, where a stranger's button could reach a router or
    /// another device. Also true when the name cannot be looked up.
    /// </summary>
    public static async Task<bool> IsLocal(string url)
    {
        try
        {
            var host = new Uri(url).DnsSafeHost;
            var addresses = IPAddress.TryParse(host, out var one) ? [one] : await Dns.GetHostAddressesAsync(host);
            return addresses.Length == 0 || addresses.Any(Private);
        }
        catch (Exception e) when (e is SocketException or ArgumentException or UriFormatException) { return true; }
    }

    static bool Private(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
        if (IPAddress.IsLoopback(address) || OnOwnNetwork(address)) return true;
        var b = address.GetAddressBytes();
        if (address.AddressFamily == AddressFamily.InterNetworkV6)
        {
            // IPv4 addresses carried inside IPv6: NAT64, 6to4 and the old compatible form.
            if (b[..12].SequenceEqual(new byte[] { 0, 0x64, 0xff, 0x9b, 0, 0, 0, 0, 0, 0, 0, 0 }) || b[..12].All(x => x == 0))
            {
                return Private(new IPAddress(b[12..]));
            }
            if (b[0] == 0x20 && b[1] == 0x02) return Private(new IPAddress(b[2..6]));
            return address.IsIPv6LinkLocal || address.IsIPv6SiteLocal || (b[0] & 0xfe) == 0xfc;
        }
        return b[0] is 0 or 10 || (b[0] == 172 && b[1] is >= 16 and <= 31) || (b[0] == 192 && b[1] == 168) ||
            (b[0] == 169 && b[1] == 254) || (b[0] == 100 && b[1] is >= 64 and <= 127) || b[0] >= 224;
    }

    /// <summary>This computer's own addresses and their subnets, which may well be public ones.</summary>
    static bool OnOwnNetwork(IPAddress address)
    {
        var target = address.GetAddressBytes();
        foreach (var own in NetworkInterface.GetAllNetworkInterfaces().SelectMany(n => n.GetIPProperties().UnicastAddresses))
        {
            var mine = own.Address.GetAddressBytes();
            if (mine.Length != target.Length) continue;
            // A very short prefix (a VPN's catch-all) would make everything local.
            var bits = own.PrefixLength is var p && p >= (mine.Length == 4 ? 8 : 32) && p <= mine.Length * 8 ? p : mine.Length * 8;
            var same = true;
            for (var i = 0; same && bits > 0; i++, bits -= 8)
            {
                var mask = bits >= 8 ? 0xff : 0xff << (8 - bits) & 0xff;
                same = (mine[i] & mask) == (target[i] & mask);
            }
            if (same) return true;
        }
        return false;
    }

    /// <summary>
    /// A client for http buttons. It follows no redirect and uses no proxy, and unless you have
    /// confirmed the request it refuses to connect into your own computer or networks.
    /// </summary>
    public static HttpClient Client(bool confirmed)
    {
        var handler = new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseProxy = false,
            UseCookies = false, // Nothing carries over from one message to the next.
            ConnectCallback = async (context, ct) =>
            {
                var addresses = await Dns.GetHostAddressesAsync(context.DnsEndPoint.Host, ct);
                if (!confirmed && addresses.Any(Private)) throw new HttpRequestException("Not confirmed.");
                var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
                try
                {
                    // To the addresses just checked, not to the name again.
                    await socket.ConnectAsync(addresses, context.DnsEndPoint.Port, ct);
                    return new NetworkStream(socket, ownsSocket: true);
                }
                catch
                {
                    socket.Dispose();
                    throw;
                }
            },
        };
        var http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(20) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("ntfy-desktop");
        return http;
    }

    /// <summary>Makes an http action's request. Null when it was accepted.</summary>
    public static async Task<string?> Send(HttpClient http, MessageButton button)
    {
        var action = button.Request!;
        try
        {
            using var request = new HttpRequestMessage(new HttpMethod((action.Method ?? "POST").ToUpperInvariant()), button.Url);
            if (action.Body is { } body) request.Content = new StringContent(body);
            foreach (var (name, value) in action.Headers ?? [])
            {
                if (request.Headers.TryAddWithoutValidation(name, value) || request.Content is null) continue;
                request.Content.Headers.Remove(name);
                request.Content.Headers.TryAddWithoutValidation(name, value);
            }
            using var response = await http.SendAsync(request);
            return response.IsSuccessStatusCode ? null : $"It answered {(int)response.StatusCode}";
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or FormatException or InvalidOperationException)
        {
            return "The address could not be reached";
        }
    }
}
