using System.Diagnostics;

namespace Matinee.Build;

/// <summary>
/// Our own shipped files (<c>Matinee.exe</c> and <c>Matinee*.dll</c>) must all say product "Matinee" at the release's
/// version: code signing restricts each signed file's product name and version, so one stray default (a library's own
/// name, 1.0.0) would get the signing request refused.
/// </summary>
internal static class ProductMetadata
{
    public const string ProductName = "Matinee";

    /// <summary>Throws <see cref="BuildFailure"/> naming every file of ours in <paramref name="folder"/> (top level) whose
    /// product name isn't <see cref="ProductName"/> or whose product version isn't <paramref name="version"/> (a
    /// <c>+commit</c> suffix is allowed).</summary>
    public static void Check(string folder, string version)
    {
        var ours = Directory.GetFiles(folder, "Matinee*.dll").Append(Path.Combine(folder, "Matinee.exe")).Where(File.Exists);
        var wrong = new List<string>();
        foreach (var file in ours.Order(StringComparer.Ordinal))
        {
            var info = FileVersionInfo.GetVersionInfo(file);
            var productVersion = info.ProductVersion?.Split('+')[0];
            if (info.ProductName != ProductName || productVersion != version)
                wrong.Add($"{Path.GetFileName(file)} (product '{info.ProductName}', version '{info.ProductVersion}')");
        }

        if (wrong.Count > 0)
            throw new BuildFailure($"not product '{ProductName}' {version}: {string.Join(", ", wrong)}. Set them in Directory.Build.props.");
    }
}
