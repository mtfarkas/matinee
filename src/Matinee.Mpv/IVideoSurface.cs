namespace Matinee.Mpv;

/// <summary>Where mpv draws. Applied before <see cref="MpvHandle.Initialize"/>. v1 renders into a native child window
/// (<see cref="ChildWindowSurface"/>); other platforms would use mpv's render API.</summary>
public interface IVideoSurface
{
    void Configure(MpvHandle mpv);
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

/// <summary>No video output (tests).</summary>
public sealed class NullVideoSurface : IVideoSurface
{
    public void Configure(MpvHandle mpv) => mpv.SetOption("vo", "null");
}
