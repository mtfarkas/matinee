using Matinee.Update;

namespace Matinee.App.Tests;

/// <summary>Inno's uninstall entries as a test sets them: the folder each kind's entry names, or none. Settable, so a test can uninstall.</summary>
internal sealed class FakeInstallRecords(string? allUsers = null, string? perUser = null) : IInstallRecords
{
    public string? AllUsers { get; set; } = allUsers;
    public string? PerUser { get; set; } = perUser;

    /// <summary>The kinds whose setup recorded its "Check for updates automatically" box as unticked.</summary>
    public HashSet<InstallKind> UpdateChecksOff { get; } = [];

    public string? FolderOf(InstallKind kind) => kind switch
    {
        InstallKind.AllUsers => AllUsers,
        InstallKind.PerUser => PerUser,
        _ => null,
    };

    public bool UpdateChecksTurnedOff(InstallKind kind) => UpdateChecksOff.Contains(kind);
}
