using NtfyTray.Core;

namespace NtfyTray.Core.Tests;

public class UpdateNoticeTests
{
    static readonly Release Newer = new(new Version(9, 1, 0), "https://github.com/Rathio12/ntfy-desktop/releases/tag/v9.1.0", "z", "s");

    [Fact]
    public void The_installed_app_offers_to_update_itself()
    {
        var clicked = false;
        var notice = Updates.Notice(Newer, () => clicked = true, automatic: true);

        Assert.Equal("Version 9.1.0 is available", notice.Title);
        Assert.Contains("installs itself", notice.Message);
        var button = Assert.Single(Buttons.For(notice));
        Assert.Equal("Update now", button.Label);
        button.Own!();
        Assert.True(clicked);
    }

    [Fact]
    public void With_automatic_updates_off_it_waits_for_you() =>
        Assert.DoesNotContain("installs itself", Updates.Notice(Newer, () => { }, automatic: false).Message);

    [Fact]
    public void A_copy_that_is_not_installed_gets_a_download_link()
    {
        var button = Assert.Single(Buttons.For(Updates.Notice(Newer, null, automatic: true)));

        Assert.Equal("Download", button.Label);
        Assert.Equal(Newer.Page, button.Url);
        Assert.Null(button.Own);
    }

    [Fact]
    public void A_message_from_a_server_cannot_make_an_app_button()
    {
        var message = NtfyMessage.Parse("""{"id":"a","event":"message","topic":"t","own":[{"label":"Update now","url":"app:x"}]}""")!;

        Assert.Empty(Buttons.For(message));
    }
}
