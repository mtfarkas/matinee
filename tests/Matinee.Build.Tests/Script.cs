using System.Diagnostics;

namespace Matinee.Build.Tests;

/// <summary>Runs a repository script with Windows PowerShell 5.1 (the oldest host the scripts support).</summary>
internal static class Script
{
    public static (int ExitCode, string Output) Run(string scriptRelativePath, params string[] args) =>
        RunWith(new Dictionary<string, string>(), scriptRelativePath, args);

    /// <summary>As <see cref="Run"/>, with environment variables set for the script (e.g. a PATH with a fake tool first).</summary>
    public static (int ExitCode, string Output) RunWith(IReadOnlyDictionary<string, string> environment, string scriptRelativePath, params string[] args)
    {
        var psi = new ProcessStartInfo("powershell.exe")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        // Started from PowerShell 7 (CI's default shell runs dotnet test), the inherited PSModulePath points 5.1 at
        // 7's own Microsoft.PowerShell.Utility, which 5.1 can't load (Get-FileHash "not recognized"). Without the
        // variable, 5.1 builds its default path.
        psi.Environment.Remove("PSModulePath");
        foreach (var (name, value) in environment) psi.Environment[name] = value;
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
