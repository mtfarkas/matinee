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

/// <summary>A fact that only runs on Linux.</summary>
public sealed class LinuxFactAttribute : FactAttribute
{
    public LinuxFactAttribute([CallerFilePath] string? sourceFilePath = null, [CallerLineNumber] int sourceLineNumber = -1)
        : base(sourceFilePath, sourceLineNumber)
    {
        if (!OperatingSystem.IsLinux()) Skip = "Linux only";
    }
}

/// <summary>A fact that needs a Secret Service (a keyring) on the session bus: Linux, run through
/// build/ci/linux-test-session.sh or in a desktop session.</summary>
public sealed class SecretServiceFactAttribute : FactAttribute
{
    public SecretServiceFactAttribute([CallerFilePath] string? sourceFilePath = null, [CallerLineNumber] int sourceLineNumber = -1)
        : base(sourceFilePath, sourceLineNumber)
    {
        if (!Available) Skip = "needs a Secret Service on the session bus (build/ci/linux-test-session.sh)";
    }

    private static readonly Lazy<bool> Probe = new(() =>
    {
        // Only inside build/ci/linux-test-session.sh (private bus, throwaway keyring): never the user's real keyring, where
        // even a probe can start GNOME Keyring and put an unlock prompt on their screen.
        if (!OperatingSystem.IsLinux() || Environment.GetEnvironmentVariable("MATINEE_TEST_KEYRING_PASSWORD") is null) return false;
        try
        {
            var probe = Task.Run(async () =>
            {
                await using var client = await Platform.Linux.SecretServiceClient.ConnectAsync(null);
                return await client.ReadAliasAsync("default") != "/";
            });
            return probe.Wait(TimeSpan.FromSeconds(5)) && probe.Result;
        }
        catch (AggregateException)
        {
            return false;
        }
    });

    public static bool Available => Probe.Value;
}
