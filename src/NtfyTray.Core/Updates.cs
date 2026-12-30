using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;

namespace NtfyTray.Core;

public sealed record Release(Version Version, string Page, string ZipUrl, string SumsUrl);

/// <summary>Finds and fetches newer releases of this app on GitHub.</summary>
public sealed class Updates(HttpClient http, Version current)
{
    const string Repository = "Rathio12/ntfy-desktop";
    const string Zip = "ntfy-desktop-windows-x64.zip";
    const string Program = "ntfy-desktop.exe";

    /// <summary>The latest release if it is newer than this one, otherwise null.</summary>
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

        var assets = root.GetProperty("assets").EnumerateArray().ToDictionary(
            a => a.GetProperty("name").GetString()!, a => a.GetProperty("browser_download_url").GetString()!);
        // Only ever download from this repository's own releases.
        var ours = $"https://github.com/{Repository}/releases/download/";
        if (!assets.TryGetValue(Zip, out var zip) || !assets.TryGetValue("SHA256SUMS.txt", out var sums) ||
            !zip.StartsWith(ours, StringComparison.Ordinal) || !sums.StartsWith(ours, StringComparison.Ordinal))
        {
            return null;
        }
        return new Release(version, root.GetProperty("html_url").GetString()!, zip, sums);
    }

    /// <summary>Downloads the release, checks its checksum and unpacks the program into the folder.</summary>
    public async Task<string> Download(Release release, string folder)
    {
        var sums = await http.GetStringAsync(release.SumsUrl);
        var expected = sums.Split('\n').Select(l => l.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .FirstOrDefault(p => p.Length == 2 && p[1].Trim() == Zip)?[0];
        var bytes = await http.GetByteArrayAsync(release.ZipUrl);
        if (!Convert.ToHexString(SHA256.HashData(bytes)).Equals(expected, StringComparison.OrdinalIgnoreCase))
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
