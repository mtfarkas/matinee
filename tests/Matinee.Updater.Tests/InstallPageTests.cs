using Matinee.Update;
using Matinee.Updater.Windows;

namespace Matinee.Updater.Tests;

public sealed class InstallPageTests
{
    private const string Default = @"C:\Users\Zoë\AppData\Local\Programs\Matinee";
    private static readonly AppVersion V070 = new(0, 7, 0);
    private readonly List<string> _adminAsked = [];

    private InstallPrompt Prompt(AppVersion? existing = null, Func<string, string?>? validate = null) =>
        new(V070, Default, existing, folder =>
        {
            _adminAsked.Add(folder);
            return folder.StartsWith(@"C:\Program Files", StringComparison.Ordinal);
        }, validate ?? (_ => null));

    [Fact]
    public void AFreshInstallOffersChangeFolderInstallAndTheShortcut()
    {
        var page = new InstallPage(Prompt());

        Assert.Equal("Install Matinee 0.7.0", page.MainText);
        Assert.Equal($"To: {Default}", page.Content);
        Assert.Equal("Add a desktop shortcut", page.CheckboxText);
        Assert.Equal([(InstallPage.ChangeFolderId, "Change folder…"), (InstallPage.InstallId, "Install")], page.Buttons);
    }

    [Fact]
    public void TheUpdatePageShowsTheFolderButOffersNoChangeFolder()
    {
        var page = new InstallPage(Prompt(new AppVersion(0, 6, 1)));

        Assert.Equal("Update Matinee 0.6.1 to 0.7.0", page.MainText);
        Assert.Equal($"In: {Default}", page.Content);
        Assert.Null(page.CheckboxText);
        Assert.DoesNotContain(page.Buttons, b => b.Id == InstallPage.ChangeFolderId);
        Assert.Equal([(InstallPage.InstallId, "Update")], page.Buttons);
    }

    [Fact]
    public void TheShieldFollowsTheCurrentFolder()
    {
        var page = new InstallPage(Prompt());
        Assert.False(page.InstallNeedsAdmin);

        Assert.Null(page.PickFolder(@"C:\Program Files\Matinee"));

        Assert.True(page.InstallNeedsAdmin);
        Assert.Equal(@"C:\Program Files\Matinee", _adminAsked[^1]);
        Assert.Equal(@"To: C:\Program Files\Matinee", page.Content);
    }

    [Fact]
    public void ARefusedPickKeepsTheFolderAndSaysWhy()
    {
        var page = new InstallPage(Prompt(validate: f => f == @"D:\Full" ? "Pick an empty folder." : null));

        Assert.Equal("Pick an empty folder.", page.PickFolder(@"D:\Full"));

        Assert.Equal(Default, page.Folder);
    }

    [Fact]
    public void InstallChecksTheFolderAgainAndCarriesTheCheckbox()
    {
        var page = new InstallPage(Prompt(validate: f => f == Default ? "Pick an empty folder." : null));

        Assert.Equal("Pick an empty folder.", page.CheckInstall());
        Assert.Null(page.PickFolder(@"D:\Empty"));
        Assert.Null(page.CheckInstall());
        Assert.Equal(new InstallChoice(@"D:\Empty", true), page.Choice(true));
    }

    [Fact]
    public void TheUpdatePageNeverAddsADesktopShortcut() =>
        Assert.Equal(new InstallChoice(Default, false), new InstallPage(Prompt(new AppVersion(0, 6, 1))).Choice(true));

    [Theory]
    [InlineData("Run Matinee to update it.", "Run Matinee to update it.", null)]
    [InlineData("Matinee couldn't be installed.\n\ndisk full", "Matinee couldn't be installed.", "disk full")]
    [InlineData("a\n\nb\n\nc", "a", "b\n\nc")]
    public void AMessageSplitsIntoHeadingAndDetail(string text, string heading, string? detail)
    {
        Assert.Equal((heading, detail), MessageText.Split(text));
    }
}
