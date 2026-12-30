using System.Net;
using System.Net.Http.Headers;
using System.Text;

namespace NtfyTray.Core;

/// <summary>ntfy servers: ntfy.sh or your own, each with an optional login.</summary>
public static class Servers
{
    public const string Default = "https://ntfy.sh";

    /// <summary>The address in one consistent form, or null if it is not a usable one.</summary>
    public static string? Normalize(string? typed)
    {
        var text = typed?.Trim() ?? "";
        if (text.Length == 0) return null;
        if (!text.Contains("://")) text = "https://" + text;
        if (!Uri.TryCreate(text, UriKind.Absolute, out var url) ||
            url.Scheme is not ("http" or "https") ||
            url.UserInfo.Length > 0 || url.Query.Length > 0 || url.Fragment.Length > 0)
        {
            return null;
        }
        return url.GetLeftPart(UriPartial.Path).TrimEnd('/');
    }

    /// <summary>
    /// A saved address, tidied. One that cannot be read is kept as it is rather than replaced, so
    /// its login is never sent to another host.
    /// </summary>
    public static string Saved(string? address) =>
        Normalize(address) ?? (string.IsNullOrWhiteSpace(address) ? Default : address.Trim());

    /// <summary>A username and password, or without a username an access token.</summary>
    public static AuthenticationHeaderValue? Login(string? user, string? secret)
    {
        if (string.IsNullOrEmpty(secret)) return null;
        return string.IsNullOrEmpty(user)
            ? new AuthenticationHeaderValue("Bearer", secret)
            : new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{user}:{secret}")));
    }

    /// <summary>Null if the server accepts the login, otherwise what is wrong.</summary>
    public static async Task<string?> Check(HttpClient http, string server, AuthenticationHeaderValue? login)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, $"{server}/v1/account");
            request.Headers.Authorization = login;
            using var response = await http.SendAsync(request);
            if (response.IsSuccessStatusCode) return null;
            return response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden
                ? "The server says the username, password or token is wrong"
                : $"The login could not be checked (server answered {(int)response.StatusCode})";
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or UriFormatException)
        {
            return "The server could not be reached, so the login could not be checked";
        }
    }
}
