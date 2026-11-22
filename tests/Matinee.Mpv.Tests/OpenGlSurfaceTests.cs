namespace Matinee.Mpv.Tests;

public class OpenGlSurfaceTests
{
    private static PlayerOptions Options(List<string>? log = null) =>
        new(true, 1.0, 64, NullAudio: true, Log: log is null ? null : log.Add);

    /// <summary>Records whether mpv had already been destroyed when it was asked to release.</summary>
    private sealed class RecordingSurface(bool canRelease) : IVideoSurface
    {
        public MpvPlayer? Player;
        public bool? DestroyedAtRelease;

        public void Configure(MpvHandle mpv) => mpv.SetOption("vo", "null");

        public ValueTask<bool> ReleaseAsync()
        {
            DestroyedAtRelease = Player!.Destroyed;
            return ValueTask.FromResult(canRelease);
        }
    }

    [Fact]
    public async Task OpenGlSurfaceSelectsLibmpvVo()
    {
        var surface = new OpenGlSurface();
        await using var player = MpvPlayer.Create(surface, Options(), a => a());

        Assert.Equal("libmpv", player.Handle.GetString("vo"));
        Assert.Same(player.Handle, surface.Mpv);
    }

    [Fact]
    public async Task DisposeReleasesSurfaceBeforeDestroy()
    {
        var surface = new RecordingSurface(canRelease: true);
        var player = surface.Player = MpvPlayer.Create(surface, Options(), a => a());

        await player.DisposeAsync();

        Assert.False(surface.DestroyedAtRelease);
        Assert.True(player.Destroyed);
    }

    [Fact]
    public async Task DisposeLeavesMpvWhenSurfaceCantRelease()
    {
        var log = new List<string>();
        var surface = new RecordingSurface(canRelease: false);
        var player = surface.Player = MpvPlayer.Create(surface, Options(log), a => a());

        await player.DisposeAsync();

        Assert.False(player.Destroyed);
        Assert.Single(log);
    }

    [Fact]
    public void RenderContextWithoutGlThrows()
    {
        using var mpv = MpvHandle.Create();
        mpv.SetOption("vo", "libmpv");
        mpv.SetOption("ao", "null");
        mpv.Initialize();

        Assert.Throws<VideoOutputException>(() => MpvRenderContext.CreateOpenGl(mpv, _ => 0, 0));
    }
}
