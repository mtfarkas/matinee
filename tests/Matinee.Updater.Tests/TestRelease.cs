using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using Matinee.Update;

namespace Matinee.Updater.Tests;

/// <summary>Signed test releases, setup exes and install folders for the setup and uninstall tests.</summary>
internal static class TestRelease
{
    /// <summary>A Matinee install of <paramref name="version"/> in <paramref name="folder"/>: the exe, the updater, a dll and the file list.</summary>
    public static void MakeInstall(string folder, string version)
    {
        if (Directory.Exists(folder)) Directory.Delete(folder, true);
        Directory.CreateDirectory(Path.Combine(folder, "lib"));
        File.WriteAllText(Path.Combine(folder, "Matinee.exe"), "exe " + version);
        File.WriteAllText(Path.Combine(folder, "Matinee.Updater.exe"), "updater " + version);
        File.WriteAllText(Path.Combine(folder, "lib", "a.dll"), "dll " + version);
        FileList.Build(folder, Parse(version)).Write(Path.Combine(folder, FileList.Name));
    }

    /// <summary>
    /// Writes a setup exe for <paramref name="version"/>: a stand-in updater exe with the package zip and its signed
    /// manifest appended. <paramref name="tamper"/> damages the zip after the manifest was signed.
    /// </summary>
    public static void WriteSetup(string output, string version, ECDsa key, bool tamper = false)
    {
        var work = output + ".parts";
        Directory.CreateDirectory(work);
        var zip = Path.Combine(work, "package.zip");
        using (var archive = ZipFile.Open(zip, ZipArchiveMode.Create))
        {
            Entry(archive, "Matinee/Matinee.exe", "exe " + version);
            Entry(archive, "Matinee/Matinee.Updater.exe", "updater " + version);
            Entry(archive, "Matinee/lib/a.dll", "dll " + version);
            Entry(archive, "Matinee/lib/b.dll", "new in " + version);
            Entry(archive, "Matinee/" + FileList.Name,
                $"version={version}\nMatinee.Updater.exe\nMatinee.exe\nlib/a.dll\nlib/b.dll\n");
        }

        var bytes = File.ReadAllBytes(zip);
        var manifest = $"{{\"schema\":1,\"version\":\"{version}\",\"tag\":\"v{version}\",\"packages\":{{\"win-x64\":"
            + $"{{\"file\":\"Matinee-{version}-win-x64.zip\",\"size\":{bytes.Length},"
            + $"\"sha256\":\"{Convert.ToHexStringLower(SHA256.HashData(bytes))}\"}}}}}}";
        var json = Encoding.UTF8.GetBytes(manifest);
        var signature = key.SignData(json, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence);

        if (tamper)
        {
            bytes[bytes.Length / 2] ^= 0xFF;
            File.WriteAllBytes(zip, bytes);
        }

        var updater = Path.Combine(work, "Matinee.Updater.exe");
        File.WriteAllText(updater, "the updater itself");
        SetupBundle.Write(updater, zip, json, signature, output);
        Directory.Delete(work, true);
    }

    public static AppVersion Parse(string version) =>
        AppVersion.TryParse(version, out var parsed) ? parsed : throw new ArgumentException(version);

    private static void Entry(ZipArchive archive, string name, string content)
    {
        using var writer = new StreamWriter(archive.CreateEntry(name).Open());
        writer.Write(content);
    }
}
