using System.Runtime.Versioning;
using Matinee.Update;
using Microsoft.Win32;

namespace Matinee.App.Updates;

/// <summary>
/// Inno Setup's uninstall entries for Matinee (<see cref="InstallerIdentity.UninstallKey"/>): HKLM's 64-bit view for an
/// all-users install, HKCU for an only-me one. Read afresh on every call.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class InnoInstallRecords : IInstallRecords
{
    public string? FolderOf(InstallKind kind)
    {
        var hive = kind switch
        {
            InstallKind.AllUsers => RegistryHive.LocalMachine,
            InstallKind.PerUser => RegistryHive.CurrentUser,
            _ => (RegistryHive?)null,
        };
        if (hive is null) return null;

        try
        {
            using var root = RegistryKey.OpenBaseKey(hive.Value, RegistryView.Registry64);
            using var key = root.OpenSubKey(InstallerIdentity.UninstallKey);
            if (key is null) return null;
            return key.GetValue(InstallerIdentity.AppPathValue) as string
                   ?? key.GetValue(InstallerIdentity.InstallLocationValue) as string;
        }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            return null;
        }
    }
}
