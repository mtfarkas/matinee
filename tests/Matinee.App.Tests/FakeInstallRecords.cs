using Matinee.Update;

namespace Matinee.App.Tests;

/// <summary>Inno's uninstall entries as a test sets them: the folder each kind's entry names, or none. Settable, so a test can uninstall.</summary>
internal sealed class FakeInstallRecords(string? allUsers = null, string? perUser = null) : IInstallRecords
{
    public string? AllUsers { get; set; } = allUsers;
    public string? PerUser { get; set; } = perUser;

    public string? FolderOf(InstallKind kind) => kind switch
    {
        InstallKind.AllUsers => AllUsers,
        InstallKind.PerUser => PerUser,
        _ => null,
    };
}
