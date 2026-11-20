namespace Matinee.Updater.Windows;

/// <summary>
/// What setup's first page shows and what its buttons do, apart from the dialog itself. The update page
/// (<see cref="InstallPrompt.ExistingVersion"/> set) shows the registered folder but has no Change folder… and no
/// shortcut checkbox: the install keeps its folder and shortcuts.
/// </summary>
internal sealed class InstallPage(InstallPrompt prompt)
{
    public const int ChangeFolderId = 100;
    public const int InstallId = 101;

    public string Folder { get; private set; } = prompt.DefaultFolder;

    private bool IsUpdate => prompt.ExistingVersion is not null;

    public string MainText => prompt.ExistingVersion is { } old
        ? $"Update Matinee {old} to {prompt.Version}"
        : $"Install Matinee {prompt.Version}";

    public string Content => IsUpdate ? $"In: {Folder}" : $"To: {Folder}";

    /// <summary>The verification checkbox's text, or null for none.</summary>
    public string? CheckboxText => IsUpdate ? null : "Add a desktop shortcut";

    /// <summary>The page's own buttons, in order; Cancel comes after them.</summary>
    public IReadOnlyList<(int Id, string Label)> Buttons => IsUpdate
        ? [(InstallId, "Update")]
        : [(ChangeFolderId, "Change folder…"), (InstallId, "Install")];

    /// <summary>Whether the install button shows the UAC shield.</summary>
    public bool InstallNeedsAdmin => prompt.NeedsAdmin(Folder);

    /// <summary>Takes a folder from the picker. Null when it is now the folder; otherwise why not, and the folder is unchanged.</summary>
    public string? PickFolder(string picked)
    {
        if (prompt.ValidateFolder(picked) is { } refused) return refused;
        Folder = picked;
        return null;
    }

    /// <summary>Null when the current folder can be installed into; otherwise why not.</summary>
    public string? CheckInstall() => prompt.ValidateFolder(Folder);

    public InstallChoice Choice(bool checkboxChecked) => new(Folder, !IsUpdate && checkboxChecked);
}
