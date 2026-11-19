using System.Diagnostics;

namespace Matinee.Build.Tests;

/// <summary>Runs a repository script with Windows PowerShell 5.1 (the oldest host the scripts support).</summary>
internal static class Script
{
    public static (int ExitCode, string Output) Run(string scriptRelativePath, params string[] args)
    {
        var psi = new ProcessStartInfo("powershell.exe")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        foreach (var a in new[] { "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File", Repo.PathOf(scriptRelativePath) })
        {
            psi.ArgumentList.Add(a);
        }
        foreach (var a in args) psi.ArgumentList.Add(a);

        using var process = Process.Start(psi)!;
        var stderr = process.StandardError.ReadToEndAsync();
        var stdout = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        return (process.ExitCode, stdout + stderr.Result);
    }
}
