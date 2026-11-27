using System.Diagnostics;

namespace Matinee.Build;

/// <summary>Runs the external tools the build commands call (dotnet, ISCC).</summary>
internal static class Processes
{
    /// <summary>
    /// Runs the tool with its output going to the console; throws if it exits non-zero, naming the tool and
    /// <paramref name="what"/> (by default the first argument, e.g. dotnet's command).
    /// </summary>
    public static void Exec(string file, string[] args, string? what = null)
    {
        using var process = Process.Start(Start(file, args, redirect: false))!;
        process.WaitForExit();
        if (process.ExitCode != 0)
            throw new BuildFailure($"{Path.GetFileName(file)} {what ?? args[0]} exited with {process.ExitCode}");
    }

    /// <summary>Runs the tool and returns its trimmed standard output; throws if it exits non-zero.</summary>
    public static string Capture(string file, string[] args)
    {
        using var process = Process.Start(Start(file, args, redirect: true))!;
        var stderr = process.StandardError.ReadToEndAsync();
        var stdout = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        if (process.ExitCode != 0) throw new BuildFailure($"{Path.GetFileName(file)} {args[0]} exited with {process.ExitCode}: {stderr.Result}");
        return stdout.Trim();
    }

    private static ProcessStartInfo Start(string file, string[] args, bool redirect)
    {
        var psi = new ProcessStartInfo(file) { UseShellExecute = false, RedirectStandardOutput = redirect, RedirectStandardError = redirect };
        foreach (var arg in args) psi.ArgumentList.Add(arg);
        return psi;
    }
}
