using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using NtfyTray.Core;

namespace NtfyTray.Core.Tests;

public class UpdateTests
{
    const string Zip = "ntfy-desktop-windows-x64.zip";
    const string Base = "https://github.com/Rathio12/ntfy-desktop/releases/download/v1.2.0/";

    static byte[] ZipWith(string name, string content)
    {
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create))
        {
            using var writer = new StreamWriter(zip.CreateEntry(name).Open());
            writer.Write(content);
        }
        return stream.ToArray();
    }

    sealed class GitHub(string tag, byte[] zip, string? digest = null, string url = Base) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            HttpContent content = request.RequestUri!.AbsolutePath.EndsWith("/releases/latest")
                ? new StringContent(JsonSerializer.Serialize(new
                {
                    tag_name = tag,
                    html_url = "https://github.com/Rathio12/ntfy-desktop/releases/tag/" + tag,
                    assets = new[]
                    {
                        new
                        {
                            name = Zip,
                            browser_download_url = url + Zip,
                            digest = digest ?? "sha256:" + Convert.ToHexString(SHA256.HashData(zip)).ToLowerInvariant(),
                        },
                    },
                }))
                : new ByteArrayContent(zip);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content });
        }
    }

    static Updates With(GitHub server) => new(new HttpClient(server), new Version(1, 1, 0));
    static string Folder() => Directory.CreateTempSubdirectory().FullName;

    [Theory]
    [InlineData("v1.2.0", true)]
    [InlineData("v1.1.0", false)]
    [InlineData("v1.0.9", false)]
    [InlineData("nightly", false)]
    public async Task Only_a_higher_version_counts(string tag, bool newer) =>
        Assert.Equal(newer, await With(new GitHub(tag, [])).Check() is not null);

    [Fact]
    public async Task Downloads_the_new_program_after_checking_it()
    {
        var updates = With(new GitHub("v1.2.0", ZipWith("ntfy-desktop.exe", "new program")));
        var release = (await updates.Check())!;

        var file = await updates.Download(release, Folder());

        Assert.Equal("new program", File.ReadAllText(file));
    }

    [Fact]
    public async Task A_download_that_does_not_match_its_checksum_is_refused()
    {
        var updates = With(new GitHub("v1.2.0", ZipWith("ntfy-desktop.exe", "tampered"), digest: "sha256:" + new string('0', 64)));
        var release = (await updates.Check())!;
        var folder = Folder();

        await Assert.ThrowsAsync<InvalidDataException>(() => updates.Download(release, folder));
        Assert.Empty(Directory.GetFiles(folder));
    }

    [Fact]
    public async Task Downloads_from_anywhere_but_this_repository_are_ignored() =>
        Assert.Null(await With(new GitHub("v1.2.0", [], url: "https://evil.example/")).Check());

    [Fact]
    public async Task A_release_without_a_checksum_is_ignored() =>
        Assert.Null(await With(new GitHub("v1.2.0", [], digest: "")).Check());

    [Theory]
    [InlineData("https://discord.com/api/webhooks/1/x", true)]
    [InlineData("http://localhost:5000/hook", true)]
    [InlineData("http://127.0.0.1/hook", true)]
    [InlineData("http://192.168.1.5/hook", false)]
    [InlineData("http://example.com/hook", false)]
    [InlineData("file:///c:/x", false)]
    public void Webhooks_must_be_encrypted_unless_they_stay_on_this_computer(string url, bool ok) =>
        Assert.Equal(ok, Webhook.IsAllowed(url));

    [Theory]
    [InlineData("https://discord.com/api/webhooks/1/x")]
    [InlineData("https://x.webhook.office.com/webhookb2/1")]
    public void A_message_cannot_disguise_a_link(string url)
    {
        var message = new NtfyMessage { Topic = "t", Message = "[your bank](https://evil.example)" };
        var payload = JsonDocument.Parse(Webhook.Payload(url, message)).RootElement.ToString();
        Assert.DoesNotContain("](https://evil", payload);
    }
}
