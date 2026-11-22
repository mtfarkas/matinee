using System.Runtime.CompilerServices;

namespace Matinee.App.Tests;

/// <summary>A fact that only runs on Windows (xunit.v3 form; the xunit 2 projects share Matinee.Core.Tests'). Tests the
/// Windows CI job must run also carry <c>[Trait("Job", "Windows")]</c>.</summary>
public sealed class WindowsFactAttribute : FactAttribute
{
    public WindowsFactAttribute(string reason = "Windows-only code",
        [CallerFilePath] string? sourceFilePath = null, [CallerLineNumber] int sourceLineNumber = -1)
        : base(sourceFilePath, sourceLineNumber)
    {
        if (!OperatingSystem.IsWindows()) Skip = $"Windows only ({reason})";
    }
}
