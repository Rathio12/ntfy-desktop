using System.Buffers.Binary;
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

    const long PixelLimit = 20_000_000;

    /// <summary>For pictures: no redirects and no cookies.</summary>
    public static HttpClient Client()
    {
        var http = new HttpClient(new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false })
        {
            Timeout = TimeSpan.FromSeconds(20),
        };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("ntfy-desktop");
        return http;
    }

    /// <summary>Reads the size from the file's header, so an oversized picture is never decoded.</summary>
    public static bool Fits(byte[] file)
    {
        var (width, height) = Size(file);
        return width > 0 && height > 0 && width <= PixelLimit && height <= PixelLimit && (long)width * height <= PixelLimit;
    }

    static (int Width, int Height) Size(ReadOnlySpan<byte> b)
    {
        if (b.Length >= 24 && b[0] == 0x89 && b[1..4].SequenceEqual("PNG"u8))
        {
            return (BinaryPrimitives.ReadInt32BigEndian(b[16..]), BinaryPrimitives.ReadInt32BigEndian(b[20..]));
        }
        if (b.Length >= 13 && b.StartsWith("GIF8"u8)) return Gif(b);
        if (b.Length < 4 || b[0] != 0xFF || b[1] != 0xD8) return default;
        // JPEG: walk the segments to the frame header, which holds the size.
        for (var at = 2; at + 9 < b.Length;)
        {
            if (b[at] != 0xFF) break;
            var marker = b[at + 1];
            if (marker == 0xFF) { at++; continue; } // Padding.
            // Markers that carry no length, or end the header: none belongs before the size.
            if (marker is 0x00 or 0x01 or (>= 0xD0 and <= 0xDA)) break;
            if (marker is >= 0xC0 and <= 0xCF and not (0xC4 or 0xC8 or 0xCC))
            {
                return (BinaryPrimitives.ReadUInt16BigEndian(b[(at + 7)..]), BinaryPrimitives.ReadUInt16BigEndian(b[(at + 5)..]));
            }
            var length = BinaryPrimitives.ReadUInt16BigEndian(b[(at + 2)..]);
            if (length < 2) break;
            at += 2 + length;
        }
        return default;
    }

    /// <summary>The screen size, only if there is a frame and every frame lies inside it.</summary>
    static (int Width, int Height) Gif(ReadOnlySpan<byte> b)
    {
        static int Word(ReadOnlySpan<byte> at) => BinaryPrimitives.ReadUInt16LittleEndian(at);
        static int Table(int flags) => (flags & 0x80) != 0 ? 3 << ((flags & 7) + 1) : 0;
        var (width, height) = (Word(b[6..]), Word(b[8..]));
        var frames = 0;
        for (var at = 13 + Table(b[10]); at < b.Length;)
        {
            var block = b[at++];
            if (block == 0x3B) break; // The end.
            if (block == 0x2C)
            {
                if (at + 10 > b.Length) return default;
                if (Word(b[at..]) + Word(b[(at + 4)..]) > width || Word(b[(at + 2)..]) + Word(b[(at + 6)..]) > height) return default;
                frames++;
                at += 9 + Table(b[at + 8]) + 1; // Descriptor, its colours and the code size.
            }
            else if (block == 0x21) at++; // Extension label.
            else return default;
            while (at < b.Length && b[at] != 0) at += b[at] + 1; // Data in pieces.
            at++;
        }
        return frames > 0 ? (width, height) : default;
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
            var bytes = buffer.ToArray();
            return Fits(bytes) ? bytes : null;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or IOException)
        {
            return null;
        }
    }
}
