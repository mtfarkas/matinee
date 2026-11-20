using System.Runtime.Versioning;
using Matinee.Update;
using Microsoft.Win32;
using static Matinee.Updater.Windows.Native;

namespace Matinee.Updater.Windows;

/// <summary>
/// The Start menu and desktop shortcuts and the installed-apps entry, all per user
/// (<c>HKCU\Software\Microsoft\Windows\CurrentVersion\Uninstall\Matinee</c>), even for a Program Files folder.
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed class WindowsShell : IShellIntegration
{
    private const string KeyPath = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\Matinee";
    private const string ShortcutName = "Matinee.lnk";

    private static string StartMenuShortcut =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), ShortcutName);

    private static string DesktopShortcut =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), ShortcutName);

    public RegisteredInstall? FindRegistered()
    {
        using var key = Registry.CurrentUser.OpenSubKey(KeyPath);
        if (key?.GetValue("InstallLocation") is not string { Length: > 0 } folder) return null;
        return new RegisteredInstall(folder,
            AppVersion.TryParse(key.GetValue("DisplayVersion") as string, out var version) ? version : null);
    }

    /// <summary>Writes the Start menu shortcut, the desktop one if asked (an existing one is never removed here), and the entry.</summary>
    public void Register(string folder, AppVersion version, long sizeBytes, bool desktopShortcut)
    {
        var exe = Path.Combine(folder, UpdateFlow.ExeName);
        CreateShortcut(StartMenuShortcut, exe, folder);
        if (desktopShortcut) CreateShortcut(DesktopShortcut, exe, folder);

        var updater = Path.Combine(folder, "Matinee.Updater.exe");
        using var key = Registry.CurrentUser.CreateSubKey(KeyPath, writable: true);
        key.SetValue("DisplayName", "Matinee");
        key.SetValue("DisplayVersion", version.ToString());
        key.SetValue("Publisher", "Matinee");
        key.SetValue("InstallLocation", folder);
        key.SetValue("DisplayIcon", exe);
        key.SetValue("EstimatedSize", (int)Math.Min(sizeBytes / 1024, int.MaxValue), RegistryValueKind.DWord);
        key.SetValue("UninstallString",
            $"{CommandLine.Quote(updater, always: true)} uninstall --install {CommandLine.Quote(folder, always: true)}");
        key.SetValue("NoModify", 1, RegistryValueKind.DWord);
        key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
    }

    public void UpdateVersion(string folder, AppVersion version)
    {
        using var key = Registry.CurrentUser.OpenSubKey(KeyPath, writable: true);
        key?.SetValue("DisplayVersion", version.ToString());
    }

    /// <summary>Removes both shortcuts and the entry.</summary>
    public void Unregister()
    {
        foreach (var shortcut in new[] { StartMenuShortcut, DesktopShortcut })
            if (File.Exists(shortcut)) File.Delete(shortcut);
        Registry.CurrentUser.DeleteSubKeyTree(KeyPath, throwOnMissingSubKey: false);
    }

    /// <summary>Writes a shortcut to <paramref name="exe"/> at <paramref name="path"/>, replacing one that is there.</summary>
    internal static void CreateShortcut(string path, string exe, string folder)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var link = Create<IShellLinkW>(CLSID_ShellLink, IID_IShellLinkW);
        try
        {
            link.SetPath(exe);
            link.SetWorkingDirectory(folder);
            link.SetDescription("Matinee");
            link.SetIconLocation(exe, 0);
            ((IPersistFile)link).Save(path, 1);
        }
        finally
        {
            Release(link);
        }
    }
}
