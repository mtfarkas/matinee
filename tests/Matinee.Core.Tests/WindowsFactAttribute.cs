namespace Matinee.Core.Tests;

/// <summary>A fact that only runs on Windows: it relies on behaviour or files other platforms don't have. Shared with the
/// Mpv and App tests (linked). Tests the Windows CI job must run also carry <c>[Trait("Job", "Windows")]</c>.</summary>
public sealed class WindowsFactAttribute : FactAttribute
{
    public WindowsFactAttribute(string reason = "relies on mandatory file-sharing violations")
    {
        if (!OperatingSystem.IsWindows()) Skip = $"Windows only ({reason})";
    }
}
