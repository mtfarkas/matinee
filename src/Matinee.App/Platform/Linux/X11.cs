using System.Runtime.InteropServices;

namespace Matinee.App.Platform.Linux;

/// <summary>An X11 connection of Matinee's own, opened once and kept for the process: mpv needs a <c>Display*</c> to
/// use VA-API hardware decoding with the render API. 0 when there's no X server (or not Linux).</summary>
internal static partial class X11
{
    private static readonly Lazy<nint> Open = new(() =>
    {
        if (!OperatingSystem.IsLinux()) return 0;
        try
        {
            return XOpenDisplay(0);
        }
        catch (DllNotFoundException)
        {
            return 0;
        }
    });

    public static nint Display => Open.Value;

    [LibraryImport("libX11.so.6")]
    private static partial nint XOpenDisplay(nint name);
}
