using Matinee.Update;

namespace Matinee.Updater.Tests;

/// <summary>A host that records what the flows ask of it. Folders are real; processes, UAC and the registry are not.</summary>
internal sealed class FakeHost : IUpdaterUi, IProcesses, IElevation, IShellIntegration
{
    public List<(string Title, string Text)> Errors { get; } = [];
    public List<string> Retries { get; } = [];
    public List<string> Started { get; } = [];
    public List<(string Exe, IReadOnlyList<string> Arguments)> Spawned { get; } = [];
    public List<int> Waited { get; } = [];
    public List<UpdaterArgs> ElevatedRuns { get; } = [];
    public List<(string Folder, AppVersion Version)> VersionUpdates { get; } = [];
    public List<InstallPrompt> Prompts { get; } = [];
    public List<(string Text, string OpenLabel)> Dones { get; } = [];
    public List<(string Folder, AppVersion Version, long Size, bool DesktopShortcut)> Registrations { get; } = [];
    public int UninstallQuestions { get; private set; }
    public int Unregistered { get; private set; }

    /// <summary>Pids reported by <see cref="RunningFrom"/>; they never exit on their own.</summary>
    public List<int> Running { get; } = [];

    public Func<bool> OnAskRetry { get; set; } = () => false;
    public Func<InstallPrompt, InstallChoice?> OnAskInstall { get; set; } = _ => null;
    public Func<bool> OnDone { get; set; } = () => false;
    public Func<bool?> OnAskUninstall { get; set; } = () => null;
    public Queue<LaunchOutcome> Launches { get; } = new();
    public Func<UpdaterArgs, int?> OnRunElevated { get; set; } = _ => null;
    public RegisteredInstall? Registered { get; set; }
    public bool IsElevated { get; set; }
    public bool Writable { get; set; } = true;

    /// <summary>Probe the real file system (<see cref="InstallFolder.IsWritable"/>) instead of answering <see cref="Writable"/>.</summary>
    public bool RealWritable { get; set; }

    public Exception? WaitThrows { get; set; }
    public Exception? ProgressThrows { get; set; }

    public UpdaterHost Host(string temp, string data, string publicKeyPem, string? self = null) =>
        new(this, this, this, this, temp, self ?? Path.Combine(temp, "Matinee.Updater.exe"), data, publicKeyPem)
        {
            IsWritable = folder => RealWritable ? InstallFolder.IsWritable(folder) : Writable,
        };

    public IProgressWindow Progress(string title, string text) => ProgressThrows is { } e ? throw e : new FakeProgress();
    /// <summary>Error dialogs and starts, in the order they happened.</summary>
    public List<string> Order { get; } = [];

    public void Error(string title, string text)
    {
        Errors.Add((title, text));
        Order.Add("error");
    }

    public bool AskRetry(string title, string text)
    {
        Retries.Add(text);
        return OnAskRetry();
    }

    public InstallChoice? AskInstall(InstallPrompt prompt)
    {
        Prompts.Add(prompt);
        return OnAskInstall(prompt);
    }

    public bool Done(string title, string text, string openLabel)
    {
        Dones.Add((text, openLabel));
        return OnDone();
    }

    public bool? AskUninstall()
    {
        UninstallQuestions++;
        return OnAskUninstall();
    }

    /// <summary>Every <see cref="WaitForExit"/> call, in order, with its timeout.</summary>
    public List<(int Pid, TimeSpan Timeout)> Waits { get; } = [];

    public bool WaitForExit(int pid, TimeSpan timeout)
    {
        Waited.Add(pid);
        Waits.Add((pid, timeout));
        if (WaitThrows is not null) throw WaitThrows;
        return !Running.Contains(pid);
    }

    public IReadOnlyList<int> RunningFrom(string folder, string exeName) => [.. Running];

    public LaunchOutcome StartAndWatch(string exe, TimeSpan watch)
    {
        Started.Add(exe);
        Order.Add("start");
        return Launches.Count > 0 ? Launches.Dequeue() : LaunchOutcome.Started;
    }

    public void Start(string exe, IReadOnlyList<string> arguments) => Spawned.Add((exe, arguments));

    public int? RunElevated(UpdaterArgs args)
    {
        ElevatedRuns.Add(args);
        return OnRunElevated(args);
    }

    public RegisteredInstall? FindRegistered() => Registered;

    public void Register(string folder, AppVersion version, long sizeBytes, bool desktopShortcut) =>
        Registrations.Add((folder, version, sizeBytes, desktopShortcut));

    public void UpdateVersion(string folder, AppVersion version) => VersionUpdates.Add((folder, version));
    public void Unregister() => Unregistered++;

    private sealed class FakeProgress : IProgressWindow
    {
        public void Report(double fraction)
        {
        }

        public void Dispose()
        {
        }
    }
}
