using System.Text;

namespace Matinee.Build;

/// <summary>
/// Appends the libmpv source note to a release body: one closing line pointing at the dependency release that holds
/// mpv's source and the build recipe (named in build/deps.json for the platform). A body that already links that release is written back
/// unchanged, so a rebuild doesn't add the line twice. The body's own lines and characters are kept as they are.
/// </summary>
internal static class ReleaseNotes
{
    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    public static void Run(string bodyFile, string outFile, string manifestPath, string platform)
    {
        var deps = DepsManifest.Load(manifestPath);
        var release = deps.Pin(platform, manifestPath).Release;
        var url = $"https://github.com/{deps.Repository}/releases/tag/{release}";

        var body = File.ReadAllText(Path.GetFullPath(bodyFile), Utf8);
        var notes = body.Contains(url, StringComparison.Ordinal)
            ? body
            : body.TrimEnd() + "\n\n" + $"The libmpv in this package is GPL-3.0-or-later; mpv's source and the build recipe are in the [{release}]({url}) release, and THIRD-PARTY-NOTICES.md says where the source of the other libraries built into it is." + "\n";
        File.WriteAllText(Path.GetFullPath(outFile), notes, Utf8);
    }
}
