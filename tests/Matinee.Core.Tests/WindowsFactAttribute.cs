namespace Matinee.Core.Tests;

/// <summary>A fact that only runs on Windows: it relies on behaviour other platforms don't have, such as mandatory file sharing.</summary>
public sealed class WindowsFactAttribute : FactAttribute
{
    public WindowsFactAttribute()
    {
        if (!OperatingSystem.IsWindows()) Skip = "Windows only (relies on mandatory file-sharing violations)";
    }
}
