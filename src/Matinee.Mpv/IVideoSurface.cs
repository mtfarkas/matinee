namespace Matinee.Mpv;

/// <summary>Where mpv draws. Applied before <see cref="MpvHandle.Initialize"/>. v1 renders into a native child window
/// (<see cref="ChildWindowSurface"/>); Linux uses mpv's render API (<see cref="OpenGlSurface"/>).</summary>
public interface IVideoSurface
{
    void Configure(MpvHandle mpv);

    /// <summary>Called first when the player is disposed, before mpv is destroyed. False means something (a render
    /// context) still holds on to mpv, so it must not be destroyed.</summary>
    ValueTask<bool> ReleaseAsync() => ValueTask.FromResult(true);
}

/// <summary>mpv's own GPU renderer (gpu-next on D3D11) into a child HWND: keeps hardware decoding, HDR and frame
/// timing as good as plain mpv. <paramref name="colorspaceHint"/> is <c>target-colorspace-hint</c> (yes / auto).</summary>
public sealed class ChildWindowSurface(nint hwnd, string colorspaceHint) : IVideoSurface
{
    public void Configure(MpvHandle mpv)
    {
        mpv.SetOption("wid", hwnd.ToString(System.Globalization.CultureInfo.InvariantCulture));
        mpv.SetOption("vo", "gpu-next");
        mpv.SetOption("gpu-api", "d3d11");
        mpv.SetOption("target-colorspace-hint", colorspaceHint);
    }
}

/// <summary>mpv renders through the render API (<c>vo=libmpv</c>) into a host's OpenGL context: the Linux video view
/// creates an <see cref="MpvRenderContext"/> on <see cref="Mpv"/> and sets <see cref="Release"/> to free it.</summary>
public sealed class OpenGlSurface : IVideoSurface
{
    public MpvHandle? Mpv { get; private set; }

    /// <summary>Frees the render context; true once it's gone.</summary>
    public Func<ValueTask<bool>>? Release { get; set; }

    public void Configure(MpvHandle mpv)
    {
        mpv.SetOption("vo", "libmpv");
        Mpv = mpv;
    }

    public ValueTask<bool> ReleaseAsync() => Release?.Invoke() ?? ValueTask.FromResult(true);
}

/// <summary>No video output (tests).</summary>
public sealed class NullVideoSurface : IVideoSurface
{
    public void Configure(MpvHandle mpv) => mpv.SetOption("vo", "null");
}
