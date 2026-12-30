using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;

namespace NtfyTray.Core;

public sealed record Release(Version Version, string Page, string ZipUrl, string Sha256);

public sealed class Updates(HttpClient http, Version current)
{
    const string Repository = "Rathio12/ntfy-desktop";
    const string Zip = "ntfy-desktop-windows-x64.zip";
    const string Program = "ntfy-desktop.exe";

    public async Task<Release?> Check()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"https://api.github.com/repos/{Repository}/releases/latest");
        request.Headers.UserAgent.ParseAdd("ntfy-desktop");
        using var response = await http.SendAsync(request);
        if (!response.IsSuccessStatusCode) return null;
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = json.RootElement;

        if (!Version.TryParse(root.GetProperty("tag_name").GetString()?.TrimStart('v'), out var version)) return null;
        if (version <= current) return null;

        var zip = root.GetProperty("assets").EnumerateArray()
            .FirstOrDefault(a => a.GetProperty("name").GetString() == Zip);
        if (zip.ValueKind != JsonValueKind.Object) return null;
        var url = zip.GetProperty("browser_download_url").GetString()!;
        // GitHub's own checksum of the uploaded file, as "sha256:<hex>".
        var digest = zip.TryGetProperty("digest", out var d) ? d.GetString() : null;
        // Only ever download from this repository's own releases.
        if (digest?.StartsWith("sha256:", StringComparison.Ordinal) != true ||
            !url.StartsWith($"https://github.com/{Repository}/releases/download/", StringComparison.Ordinal))
        {
            return null;
        }
        return new Release(version, root.GetProperty("html_url").GetString()!, url, digest["sha256:".Length..]);
    }

    public static NtfyMessage Notice(Release release, Action? install, bool automatic)
    {
        var notice = AlertRouter.Notice($"Version {release.Version} is available",
            install is null ? "Download it to update."
            : automatic ? "It installs itself once you close this, or update now."
            : "Update when it suits you.", 3);
        notice.Own =
        [
            install is null
                ? new MessageButton("Download", release.Page)
                : new MessageButton("Update now", release.Page) { Own = install },
        ];
        return notice;
    }

    public async Task<string> Download(Release release, string folder)
    {
        var bytes = await http.GetByteArrayAsync(release.ZipUrl);
        if (!Convert.ToHexString(SHA256.HashData(bytes)).Equals(release.Sha256, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("The download does not match the release's checksum.");
        }

        using var zip = new ZipArchive(new MemoryStream(bytes));
        var entry = zip.GetEntry(Program) ?? throw new InvalidDataException($"The release holds no {Program}.");
        Directory.CreateDirectory(folder);
        var file = Path.Combine(folder, Program + ".new");
        entry.ExtractToFile(file, overwrite: true);
        return file;
    }
}
