using Matinee.App.Features.Search;
using Matinee.App.Features.Shell;
using Matinee.Core;
using Microsoft.Extensions.Time.Testing;

namespace Matinee.App.Tests;

public sealed class SearchViewModelTests : IDisposable
{
    private readonly ShellFixture _f = new();
    private readonly FakeTimeProvider _time = new();

    public void Dispose() => _f.Dispose();

    private SearchViewModel Create() => new(_f.Context with { Time = _time }, new ShellViewModel(_f.Context));

    private int Searches => _f.Server.Calls.Count(c => c.StartsWith("SearchAsync", StringComparison.Ordinal));

    [Fact]
    public async Task SearchWaits300msAfterLastKeystroke()
    {
        _f.Server.Search = _ => [ShellFixture.Item("movie-1")];
        var vm = Create();

        vm.Query = "bl";
        vm.Query = "bla";
        vm.Query = "blade";
        _time.Advance(TimeSpan.FromMilliseconds(299));
        await vm.SearchSettled();
        Assert.Equal(0, Searches);

        _time.Advance(TimeSpan.FromMilliseconds(1));
        await vm.SearchSettled();
        Assert.Equal(["SearchAsync(blade, 40)"], _f.Server.Calls);
        Assert.False(vm.IsSearching);
    }

    [Fact]
    public async Task NewKeystrokeCancelsPendingSearch()
    {
        var gate = new TaskCompletionSource();
        _f.Server.Search = q => [ShellFixture.Item(q)];
        _f.Server.BeforeCall = async (_, ct) => await gate.Task.WaitAsync(ct);
        var vm = Create();

        vm.Query = "first";
        _time.Advance(TimeSpan.FromMilliseconds(300));
        Assert.True(vm.IsSearching);
        vm.Query = "second";
        _time.Advance(TimeSpan.FromMilliseconds(300));
        gate.SetResult();
        await vm.SearchSettled();

        var group = Assert.Single(vm.Results);
        Assert.Equal(["second"], group.Items.Select(c => c.Item.Id));
    }

    [Theory]
    [InlineData("")]
    [InlineData("a")]
    [InlineData("  a  ")]
    public async Task ShortQueryDoesNotSearch(string query)
    {
        var vm = Create();

        vm.Query = query;
        _time.Advance(TimeSpan.FromSeconds(1));
        await vm.SearchSettled();

        Assert.Equal(0, Searches);
        Assert.False(vm.NoResults);
    }

    [Fact]
    public async Task ResultsGroupedByKind()
    {
        _f.Server.Search = _ =>
        [
            ShellFixture.Item("ep-1", MediaItemKind.Episode, seriesId: "s"),
            ShellFixture.Item("movie-1"),
            new MediaItem("series-1", "Show", MediaItemKind.Series, null, null, null, null, null, null, false),
            ShellFixture.Item("movie-2"),
        ];
        var vm = Create();

        vm.Query = "lights";
        _time.Advance(TimeSpan.FromMilliseconds(300));
        await vm.SearchSettled();

        Assert.Equal(["Movies", "Shows", "Episodes"], vm.Results.Select(g => g.Title));
        Assert.Equal(["movie-1", "movie-2"], vm.Results[0].Items.Select(c => c.Item.Id));
        Assert.True(vm.Results[0].IsPoster);
        Assert.False(vm.Results[2].IsPoster);
    }

    [Fact]
    public async Task EpisodeResultsShowEpisodeNameAndWhereItIs()
    {
        _f.Server.Search = _ =>
        [
            new MediaItem("ep-1", "The Lighthouse", MediaItemKind.Episode, "s", "Northern Lights", 2, 5, TimeSpan.FromMinutes(44), null, false),
            new MediaItem("ep-2", "Untitled", MediaItemKind.Episode, "s", "Northern Lights", null, null, null, null, false),
        ];
        var vm = Create();

        vm.Query = "lighthouse";
        _time.Advance(TimeSpan.FromMilliseconds(300));
        await vm.SearchSettled();

        var episodes = Assert.Single(vm.Results).Items;
        Assert.Equal(("The Lighthouse", "Northern Lights · S2 E5"), (episodes[0].Title, episodes[0].Subtitle));
        Assert.Equal(("Untitled", "Northern Lights"), (episodes[1].Title, episodes[1].Subtitle));
    }

    [Fact]
    public async Task NoResultsFlag()
    {
        var vm = Create();

        vm.Query = "zzz";
        _time.Advance(TimeSpan.FromMilliseconds(300));
        await vm.SearchSettled();

        Assert.True(vm.NoResults);
        Assert.Empty(vm.Results);
    }

    [Fact]
    public async Task UnreachableShowsMessage()
    {
        _f.Server.Throws["SearchAsync"] = new HttpRequestException("down");
        var vm = Create();

        vm.Query = "blade";
        _time.Advance(TimeSpan.FromMilliseconds(300));
        await vm.SearchSettled();

        Assert.Equal("Can't reach Pi.", vm.ErrorMessage);
        Assert.False(vm.NoResults);
    }
}
