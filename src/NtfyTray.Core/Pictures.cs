using System.Net.Http.Headers;

namespace NtfyTray.Core;

/// <summary>Image attachments shown on the card.</summary>
public static class Pictures
{
    public const int Limit = 5 * 1024 * 1024;

    /// <summary>
    /// Only from the message's own server: loading a sender's own address would tell them this
    /// computer is on and where it is.
    /// </summary>
    public static bool CanPreview(NtfyMessage m)
    {
        if (m.Attachment is not { Url: { } url } file || file.Size > Limit) return false;
        // The login goes along, so only the server's own attachment folder is ever asked.
        if (!Uri.TryCreate(url, UriKind.Absolute, out var at) || !Uri.TryCreate(m.Server, UriKind.Absolute, out var server) ||
            at.Scheme != server.Scheme || at.Authority != server.Authority ||
            !at.AbsolutePath.StartsWith(server.AbsolutePath.TrimEnd('/') + "/file/", StringComparison.Ordinal) ||
            at.AbsolutePath.Contains("%2f", StringComparison.OrdinalIgnoreCase) ||
            at.AbsolutePath.Contains("%5c", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }
        return file.Type is { } type
            ? type is "image/png" or "image/jpeg" or "image/gif"
            : Path.GetExtension(at.AbsolutePath).ToLowerInvariant() is ".png" or ".jpg" or ".jpeg" or ".gif";
    }

    public static async Task<byte[]?> Fetch(HttpClient http, NtfyMessage m, AuthenticationHeaderValue? login)
    {
        if (!CanPreview(m)) return null;
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, m.Attachment!.Url);
            request.Headers.Authorization = login;
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);
            if (!response.IsSuccessStatusCode) return null;
            await using var stream = await response.Content.ReadAsStreamAsync();
            var buffer = new MemoryStream();
            var chunk = new byte[64 * 1024];
            int read;
            while ((read = await stream.ReadAsync(chunk)) > 0)
            {
                if (buffer.Length + read > Limit) return null;
                buffer.Write(chunk, 0, read);
            }
            return buffer.ToArray();
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or IOException)
        {
            return null;
        }
    }
}
