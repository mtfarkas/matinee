using Matinee.Core.Playback;

namespace Matinee.Core.Tests;

public sealed class PlaybackSessionQueueTests : PlaybackSessionTestBase
{
    private static readonly MediaItem E1 = Episode("ep1", 1, 1);
    private static readonly MediaItem E2 = Episode("ep2", 1, 2);
    private static readonly MediaItem E3 = Episode("ep3", 2, 1);

    public PlaybackSessionQueueTests() => Server.Episodes = _ => [E1, E2, E3];

    private async Task<PlaybackSession> Play(PlayQueue queue)
    {
        var session = Session();
        await session.StartAsync(Request(queue.First!) with { Queue = queue }, CancellationToken.None);
        return session;
    }

    private async Task EndOfFile(PlaybackSession session)
    {
        At(TimeSpan.FromMinutes(24), TimeSpan.FromMinutes(24));
        Player.RaiseEnded();
        await session.PendingEnd!;
    }

    [Fact]
    public async Task NextFollowsTheQueueNotAiredOrder()
    {
        var session = await Play(PlayQueue.Of([E3, E1, E2], shuffle: false));

        Assert.Equal(E1, session.NextEpisode);
        await session.PlayNextEpisodeAsync();
        Assert.Equal(E1, session.Current.Item);
        Assert.Equal(E2, session.NextEpisode);
        Assert.Same(session.Queue, session.Queue); // kept across switches
        Assert.NotNull(session.Queue);
    }

    [Fact]
    public async Task EndOfFileOffersTheNextQueuedItem()
    {
        var session = await Play(PlayQueue.Of([E3, E1], shuffle: false));

        await EndOfFile(session);

        Assert.Equal(E1, session.Next!.Episode);
    }

    [Fact]
    public async Task EndOfTheQueueFinishesEvenWithEpisodesLeft()
    {
        var session = await Play(PlayQueue.Of([E1], shuffle: false));
        var finished = false;
        session.Finished += () => finished = true;

        Assert.Null(session.NextEpisode);
        await EndOfFile(session);

        Assert.True(finished);
        Assert.Null(session.Next);
    }

    [Fact]
    public async Task MoviesInAQueuePlayOnFromOneToTheNext()
    {
        var film2 = Movie() with { Id = "movie2", Name = "Film 2" };
        var session = await Play(PlayQueue.Of([Movie(), film2], shuffle: false));

        Assert.Equal(film2, session.NextEpisode);
        await EndOfFile(session);
        Assert.Equal(film2, session.Next!.Episode);
    }

    [Fact]
    public async Task PickingAnEpisodeInTheQueueContinuesFromThere()
    {
        var session = await Play(PlayQueue.Of([E3, E1, E2], shuffle: false));

        await session.PlayEpisodeAsync(E1, CancellationToken.None);

        Assert.Equal(E2, session.NextEpisode);
    }

    [Fact]
    public async Task PickingAnEpisodeOutsideTheQueueDropsIt()
    {
        var session = await Play(PlayQueue.Of([E3, E2], shuffle: false));

        await session.PlayEpisodeAsync(E1, CancellationToken.None);

        Assert.Null(session.Queue);
        Assert.Equal(E2, session.NextEpisode); // aired order again
    }
}
