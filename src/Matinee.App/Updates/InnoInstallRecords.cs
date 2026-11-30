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
    public string? FolderOf(InstallKind kind) =>
        Read(kind, InstallerIdentity.UninstallKey, key => key.GetValue(InstallerIdentity.AppPathValue) as string
                                                          ?? key.GetValue(InstallerIdentity.InstallLocationValue) as string);

    public bool UpdateChecksTurnedOff(InstallKind kind) =>
        Read(kind, InstallerIdentity.ChoicesKey, key => key.GetValue(InstallerIdentity.AutomaticUpdateChecksValue) is 0);

    // The hive of an install kind (none for portable), its 64-bit view; default when the key or the hive can't be read.
    private static T? Read<T>(InstallKind kind, string subkey, Func<RegistryKey, T?> read)
    {
        var hive = kind switch
        {
            InstallKind.AllUsers => RegistryHive.LocalMachine,
            InstallKind.PerUser => RegistryHive.CurrentUser,
            _ => (RegistryHive?)null,
        };
        if (hive is null) return default;

        try
        {
            using var root = RegistryKey.OpenBaseKey(hive.Value, RegistryView.Registry64);
            using var key = root.OpenSubKey(subkey);
            return key is null ? default : read(key);
        }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            return default;
        }
    }
}
