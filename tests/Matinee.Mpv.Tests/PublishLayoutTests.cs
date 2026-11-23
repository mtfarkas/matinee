using System.Diagnostics;
using System.Security.Cryptography;

using Matinee.Core.Tests;

namespace Matinee.Mpv.Tests;

public class PublishLayoutTests
{
    private const string PinnedSha256 = "88504ee5560942a955405e99dfb5971368e4cf851321f36565bf2a667271db1b";

    [WindowsFact("checks the shipped win-x64 libmpv")]
    [Trait("Category", "Publish")]
    [Trait("Job", "Windows")]
    public void PublishOutputCarriesPinnedLibmpv()
    {
        // A library publish is enough to show the DLL flows into publish output (the app's publish uses the same item).
        var repo = FindRepoRoot();
        var output = Path.Combine(Path.GetTempPath(), "matinee-publish-test", Guid.NewGuid().ToString("N"));
        try
        {
            var psi = new ProcessStartInfo("dotnet", $"publish \"{Path.Combine(repo, "src", "Matinee.Mpv", "Matinee.Mpv.csproj")}\" -c Release -o \"{output}\"")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true, // From a runner without a console (an IDE), dotnet would otherwise flash one up.
            };
            using var process = Process.Start(psi)!;
            var log = process.StandardOutput.ReadToEnd() + process.StandardError.ReadToEnd();
            process.WaitForExit();
            Assert.True(process.ExitCode == 0, log);

            var dll = Path.Combine(output, "libmpv-2.dll");
            Assert.True(File.Exists(dll), "libmpv-2.dll is missing from the publish output");
            using var stream = File.OpenRead(dll);
            Assert.Equal(PinnedSha256, Convert.ToHexStringLower(SHA256.HashData(stream)));
        }
        finally
        {
            if (Directory.Exists(output)) Directory.Delete(output, recursive: true);
        }
    }

    private static string FindRepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "Matinee.slnx"))) return dir.FullName;
        throw new InvalidOperationException("Matinee.slnx not found above the test output.");
    }
}
