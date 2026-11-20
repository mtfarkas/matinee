using Matinee.Update;

namespace Matinee.Updater;

/// <summary>The updater's dialogs. On Windows: task dialogs and the folder picker.</summary>
public interface IUpdaterUi
{
    /// <summary>A progress dialog; the Windows one only appears once the work has run for 500 ms.</summary>
    IProgressWindow Progress(string title, string text);

    void Error(string title, string text);

    /// <summary>Retry / Cancel. True for Retry.</summary>
    bool AskRetry(string title, string text);

    /// <summary>Setup's first page. Null when cancelled.</summary>
    InstallChoice? AskInstall(InstallPrompt prompt);

    /// <summary>A result with an open button and Close. True when the open button was chosen.</summary>
    bool Done(string title, string text, string openLabel);

    /// <summary>Uninstall's question. Null when cancelled, otherwise whether to also remove settings and sign-in.</summary>
    bool? AskUninstall();
}

public interface IProgressWindow : IDisposable
{
    void Report(double fraction);
}

/// <summary>
/// What setup's first page asks about, and how it checks a chosen folder. With <see cref="ExistingVersion"/> set it is
/// the update page ("Update Matinee {ExistingVersion} to {Version} in {DefaultFolder}"): the folder is the registered
/// install and is fixed, so the page offers no Change folder…; setup refuses any other folder.
/// </summary>
public sealed record InstallPrompt(AppVersion Version, string DefaultFolder, AppVersion? ExistingVersion,
    Func<string, bool> NeedsAdmin, Func<string, string?> ValidateFolder);

/// <summary>What the user picked on setup's first page.</summary>
public sealed record InstallChoice(string Folder, bool DesktopShortcut);

public enum LaunchOutcome { Started, Failed }

public interface IProcesses
{
    /// <summary>Waits for the process to exit. True if it has exited (or never existed).</summary>
    bool WaitForExit(int pid, TimeSpan timeout);

    /// <summary>The ids of the running processes named <paramref name="exeName"/> whose exe is in <paramref name="folder"/>.</summary>
    IReadOnlyList<int> RunningFrom(string folder, string exeName);

    /// <summary>Starts the exe, never elevated by us, and watches it: started means still running, or exited with 0, after <paramref name="watch"/>.</summary>
    LaunchOutcome StartAndWatch(string exe, TimeSpan watch);

    /// <summary>Starts the exe with these arguments (each its own item, no quoting) and doesn't wait. Never elevated by us.</summary>
    void Start(string exe, IReadOnlyList<string> arguments);
}

public interface IElevation
{
    bool IsElevated { get; }

    /// <summary>Runs an elevated copy of the updater with these arguments and waits for it. Its exit code, or null if UAC was declined.</summary>
    int? RunElevated(UpdaterArgs args);
}

/// <summary>Shortcuts and the installed-apps entry.</summary>
public interface IShellIntegration
{
    RegisteredInstall? FindRegistered();
    void Register(string folder, AppVersion version, long sizeBytes, bool desktopShortcut);
    void UpdateVersion(string folder, AppVersion version);
    void Unregister();
}

/// <summary>The installed-apps entry: its install location and version (null if unreadable).</summary>
public sealed record RegisteredInstall(string Folder, AppVersion? Version);

/// <summary>Everything the updater flows need from the platform.</summary>
public sealed record UpdaterHost(IUpdaterUi Ui, IProcesses Processes, IElevation Elevation, IShellIntegration Shell,
    string TempPath, string SelfPath, string DataDirectory, string PublicKeyPem)
{
    /// <summary>Whether the folder can be swapped without admin rights. <see cref="InstallFolder.IsWritable"/>; replaceable in tests.</summary>
    public Func<string, bool> IsWritable { get; init; } = InstallFolder.IsWritable;
}
