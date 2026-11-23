using System.Runtime.CompilerServices;
using Xunit.v3;

namespace Matinee.Tests;

/// <summary>A fact that only runs on Windows: skipped elsewhere, and tagged <c>Job=Windows</c> so the Windows CI job,
/// which runs only that tag, picks it up. One attribute does both, so a Windows-only test can't end up running
/// nowhere.</summary>
public sealed class WindowsFactAttribute : FactAttribute, ITraitAttribute
{
    public WindowsFactAttribute(string reason = "Windows-only behaviour",
        [CallerFilePath] string? sourceFilePath = null, [CallerLineNumber] int sourceLineNumber = -1)
        : base(sourceFilePath, sourceLineNumber)
    {
        if (!OperatingSystem.IsWindows()) Skip = $"Windows only ({reason})";
    }

    public IReadOnlyCollection<KeyValuePair<string, string>> GetTraits() => [new("Job", "Windows")];
}
