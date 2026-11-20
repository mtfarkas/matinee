using Matinee.App.Navigation;

namespace Matinee.App.Tests;

public class NavigatorTests
{
    private sealed class TestPage(string name) : PageViewModel
    {
        public string Name { get; } = name;
        public int Loads { get; private set; }
        public CancellationToken Token { get; private set; }

        public override Task OnNavigatedToAsync(CancellationToken ct)
        {
            Loads++;
            Token = ct;
            return Task.CompletedTask;
        }
    }

    private sealed class FailingPage : PageViewModel
    {
        public override Task OnNavigatedToAsync(CancellationToken ct) => throw new HttpRequestException("down");
        protected override string DescribeError(Exception error) => "Can't reach Pi.";
    }

    [Fact]
    public void NavigatorPushBackReset()
    {
        var nav = new Navigator();
        var home = new TestPage("home");
        var details = new TestPage("details");

        nav.Push(home);
        Assert.Same(home, nav.Current);
        Assert.False(nav.CanGoBack);

        nav.Push(details);
        Assert.Same(details, nav.Current);
        Assert.True(nav.CanGoBack);

        nav.GoBack();
        Assert.Same(home, nav.Current);
        Assert.Equal(1, home.Loads); // going back does not reload

        var library = new TestPage("library");
        nav.Push(details);
        nav.Reset(library);
        Assert.Same(library, nav.Current);
        Assert.False(nav.CanGoBack);
    }

    [Fact]
    public void PopToRootKeepsRootAndClosesTheRest()
    {
        var nav = new Navigator();
        var home = new TestPage("home");
        var a = new TestPage("a");
        var b = new TestPage("b");
        nav.Push(home);
        nav.Push(a);
        nav.Push(b);

        nav.PopToRoot();

        Assert.Same(home, nav.Current);
        Assert.False(nav.CanGoBack);
        Assert.True(a.Token.IsCancellationRequested && b.Token.IsCancellationRequested);
        Assert.False(home.Token.IsCancellationRequested);
        Assert.Equal(1, home.Loads);
    }

    [Fact]
    public void GoBackOnRootDoesNothing()
    {
        var nav = new Navigator();
        var home = new TestPage("home");
        nav.Push(home);

        nav.GoBack();

        Assert.Same(home, nav.Current);
        Assert.False(home.Token.IsCancellationRequested);
    }

    [Fact]
    public void LeavingPageCancelsItsToken()
    {
        var nav = new Navigator();
        var home = new TestPage("home");
        var details = new TestPage("details");
        nav.Push(home);
        nav.Push(details);

        Assert.False(home.Token.IsCancellationRequested); // covered, not left

        nav.GoBack();
        Assert.True(details.Token.IsCancellationRequested);

        nav.Reset(new TestPage("library"));
        Assert.True(home.Token.IsCancellationRequested);
    }

    [Fact]
    public async Task LoadFailureBecomesErrorMessageAndRetryReruns()
    {
        var nav = new Navigator();
        var page = new FailingPage();

        nav.Push(page);
        await page.CurrentLoad!;

        Assert.Equal("Can't reach Pi.", page.ErrorMessage);
        Assert.False(page.IsLoading);
        await page.RetryCommand.ExecuteAsync(null);
        Assert.Equal("Can't reach Pi.", page.ErrorMessage);
    }

    private sealed class RevealPage : PageViewModel
    {
        public int Reveals { get; private set; }
        protected internal override void OnRevealed() => Reveals++;
    }

    [Fact]
    public void GoBackRevealsThePageUnderneath()
    {
        var nav = new Navigator();
        var home = new RevealPage();
        var details = new RevealPage();
        var player = new RevealPage();

        nav.Push(home);
        nav.Push(details);
        nav.Push(player);
        Assert.Equal((0, 0, 0), (home.Reveals, details.Reveals, player.Reveals));

        nav.GoBack();
        Assert.Equal((0, 1), (home.Reveals, details.Reveals));

        nav.Push(new RevealPage());
        nav.PopToRoot();
        Assert.Equal(1, home.Reveals);
    }

    private sealed class OverlappingPage : PageViewModel
    {
        public List<TaskCompletionSource> Loads { get; } = [];

        public override Task OnNavigatedToAsync(CancellationToken ct)
        {
            var load = new TaskCompletionSource();
            Loads.Add(load);
            return load.Task;
        }

        public Task Reload() => ReloadAsync();
    }

    [Fact]
    public async Task SupersededLoadFailureDoesNotShowAnError()
    {
        var page = new OverlappingPage();
        page.Open();
        var first = page.CurrentLoad!;
        var second = page.Reload();

        page.Loads[0].SetException(new HttpRequestException("down"));
        await first;
        Assert.Null(page.ErrorMessage);
        Assert.True(page.IsLoading);

        page.Loads[1].SetResult();
        await second;
        Assert.Null(page.ErrorMessage);
        Assert.False(page.IsLoading);
    }
}
