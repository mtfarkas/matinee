using Matinee.Build;
using Matinee.Build.Libmpv;

return await Cli.RunAsync(args);

internal static class Cli
{
    private const string Usage = """
        Matinee build tool. Run with: dotnet run --project build/Matinee.Build -- <command> [options]

          fetch-deps     [--platform win-x64] [--manifest FILE] [--root DIR] [--assets-dir DIR] [--download-base URL]
                         [--with-sources]
                         Fetches the pinned libmpv (build/deps.json) into lib/; with --with-sources, also its source
                         archives into lib/mpv/source/.
          publish        [--platform win-x64]
                         Builds the self-contained package (artifacts/Matinee-<version>-<platform>.zip) and checks it.
          release-notes  --body-file FILE --out-file FILE [--manifest FILE] [--platform win-x64]
                         Appends the libmpv source note to a release body.
          release-assets --dir DIR --version VERSION [--public-key FILE]
                         Writes SHA256SUMS.txt and release.json for the packages in DIR and signs both (.sig) with the
                         PEM key in the RELEASE_SIGNING_KEY environment variable, checked against FILE
                         (default build/release-signing.pub.pem).
          libmpv-pin     --recipe DIR --recipe-commit SHA [--out FILE] [--as-of DATE]
                         Resolves every source the (patched) shinchiro recipe in DIR fetches to an exact commit or
                         SHA-256 and writes them (default build/libmpv/pins.json). --as-of resolves each git ref to
                         its commit at that date instead of today's head.
          libmpv-apply-pins --recipe DIR --recipe-commit SHA [--pins FILE]
                         Rewrites the recipe in DIR (at commit SHA) to fetch exactly its pins; fails on anything unpinned.
          libmpv-switch  --release TAG --archive FILE --sums FILE [--manifest FILE] [--csproj FILE]
                         Points build/deps.json (win-x64) and src/Matinee.Mpv's MpvDllSha256 at a new libmpv deps release.
          libmpv-sources --sources DIR --build DIR --recipe DIR --out DIR [--pins FILE] [--patches DIR]
                         After a build, writes the exact source set of the libmpv it made (sources DIR is the recipe's
                         SINGLE_SOURCE_LOCATION, build DIR its build folder), with pins.json, our patches (default build/libmpv/patches) and SHA256SUMS.
        """;

    public static async Task<int> RunAsync(string[] args)
    {
        if (args.Length == 0 || args[0] is "-h" or "--help" or "help")
        {
            Console.WriteLine(Usage);
            return args.Length == 0 ? 2 : 0;
        }
        var command = args[0];
        try
        {
            var options = ParseOptions(args.Skip(1).ToArray());
            string Get(string name, string fallback) => options.TryGetValue(name, out var v) ? v : fallback;
            string Require(string name) => options.TryGetValue(name, out var v) ? v : throw new BuildFailure($"--{name} is required");
            var platform = Get("platform", "win-x64");

            switch (command)
            {
                case "fetch-deps":
                    await FetchDeps.RunAsync(new FetchOptions(
                        platform,
                        Get("manifest", Path.Combine(Files.RepoRoot, "build", "deps.json")),
                        Get("root", Files.RepoRoot),
                        options.GetValueOrDefault("assets-dir"),
                        Get("download-base", "https://github.com"),
                        WithSources: options.ContainsKey("with-sources")), Console.Out);
                    return 0;
                case "publish":
                    Publish.Run(platform, Console.Out);
                    return 0;
                case "release-notes":
                    ReleaseNotes.Run(Require("body-file"), Require("out-file"),
                        Get("manifest", Path.Combine(Files.RepoRoot, "build", "deps.json")), platform);
                    return 0;
                case "release-assets":
                    // The private key never goes on the command line, where it would show in the job's log and process list.
                    var publicKey = Get("public-key", Path.Combine(Files.RepoRoot, "build", "release-signing.pub.pem"));
                    if (!File.Exists(publicKey)) throw new BuildFailure($"no public key at {publicKey}");
                    ReleaseAssets.Run(Require("dir"), Require("version"),
                        Environment.GetEnvironmentVariable("RELEASE_SIGNING_KEY") ?? "", File.ReadAllText(publicKey), Console.Out);
                    return 0;
                case "libmpv-pin":
                    using (var http = new HttpDownloader())
                    {
                        PinCommand.Run(Require("recipe"), Require("recipe-commit"),
                            Get("out", Path.Combine(Files.RepoRoot, "build", "libmpv", "pins.json")), new GitRemote(), http, Console.Out,
                            options.TryGetValue("as-of", out var asOf) ? DateTimeOffset.Parse(asOf, System.Globalization.CultureInfo.InvariantCulture) : null);
                    }
                    return 0;
                case "libmpv-apply-pins":
                    ApplyPins.Run(Require("recipe"), Require("recipe-commit"),
                        Get("pins", Path.Combine(Files.RepoRoot, "build", "libmpv", "pins.json")), Console.Out);
                    return 0;
                case "libmpv-switch":
                    Switch.Run(Require("release"), Require("archive"), Require("sums"),
                        Get("manifest", Path.Combine(Files.RepoRoot, "build", "deps.json")),
                        Get("csproj", Path.Combine(Files.RepoRoot, "src", "Matinee.Mpv", "Matinee.Mpv.csproj")));
                    return 0;
                case "libmpv-sources":
                    CollectSources.Run(Require("sources"), Require("build"), Get("pins", Path.Combine(Files.RepoRoot, "build", "libmpv", "pins.json")),
                        Require("recipe"), Get("patches", Path.Combine(Files.RepoRoot, "build", "libmpv", "patches")), Require("out"), Console.Out);
                    return 0;
                default:
                    Console.Error.WriteLine($"unknown command '{command}'\n\n{Usage}");
                    return 2;
            }
        }
        catch (BuildFailure failure)
        {
            Console.Error.WriteLine($"{command} failed: {failure.Message}");
            return 1;
        }
    }

    private static Dictionary<string, string> ParseOptions(string[] args)
    {
        var options = new Dictionary<string, string>();
        for (var i = 0; i < args.Length; i++)
        {
            if (!args[i].StartsWith("--", StringComparison.Ordinal))
                throw new BuildFailure($"expected '--name value' or '--flag', got '{args[i]}'");
            // A name followed by another --name (or nothing) is a flag.
            options[args[i][2..]] = i + 1 < args.Length && !args[i + 1].StartsWith("--", StringComparison.Ordinal) ? args[++i] : "true";
        }
        return options;
    }
}
