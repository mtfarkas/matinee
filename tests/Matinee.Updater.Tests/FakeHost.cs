using Matinee.Update;

namespace Matinee.Updater.Tests;

/// <summary>A host that records what the flows ask of it. Folders are real; processes, UAC and the registry are not.</summary>
internal sealed class FakeHost : IUpdaterUi, IProcesses, IElevation, IShellIntegration
{
    public List<(string Title, string Text)> Errors { get; } = [];
    public List<string> Retries { get; } = [];
    public List<string> Started { get; } = [];
    public List<int> Waited { get; } = [];
    public List<UpdaterArgs> ElevatedRuns { get; } = [];
    public List<(string Folder, AppVersion Version)> VersionUpdates { get; } = [];

    /// <summary>Pids reported by <see cref="RunningFrom"/>; they never exit on their own.</summary>
    public List<int> Running { get; } = [];

    public Func<bool> OnAskRetry { get; set; } = () => false;
    public Queue<LaunchOutcome> Launches { get; } = new();
    public Func<UpdaterArgs, int?> OnRunElevated { get; set; } = _ => null;
    public RegisteredInstall? Registered { get; set; }
    public bool IsElevated { get; set; }
    public bool Writable { get; set; } = true;
    public Exception? WaitThrows { get; set; }

    public UpdaterHost Host(string temp, string data, string publicKeyPem) =>
        new(this, this, this, this, temp, Path.Combine(temp, "Matinee.Updater.exe"), data, publicKeyPem)
        {
            IsWritable = _ => Writable,
        };

    public IProgressWindow Progress(string title, string text) => new FakeProgress();
    public void Error(string title, string text) => Errors.Add((title, text));

    public bool AskRetry(string title, string text)
    {
        Retries.Add(text);
        return OnAskRetry();
    }

    public InstallChoice? AskInstall(InstallPrompt prompt) => throw new NotSupportedException();
    public bool Done(string title, string text, string openLabel) => throw new NotSupportedException();
    public bool? AskUninstall() => throw new NotSupportedException();

    public bool WaitForExit(int pid, TimeSpan timeout)
    {
        Waited.Add(pid);
        if (WaitThrows is not null) throw WaitThrows;
        return !Running.Contains(pid);
    }

    public IReadOnlyList<int> RunningFrom(string folder, string exeName) => [.. Running];

    public LaunchOutcome StartAndWatch(string exe, TimeSpan watch)
    {
        Started.Add(exe);
        return Launches.Count > 0 ? Launches.Dequeue() : LaunchOutcome.Started;
    }

    public int? RunElevated(UpdaterArgs args)
    {
        ElevatedRuns.Add(args);
        return OnRunElevated(args);
    }

    public RegisteredInstall? FindRegistered() => Registered;
    public void Register(string folder, AppVersion version, long sizeBytes, bool desktopShortcut) => throw new NotSupportedException();
    public void UpdateVersion(string folder, AppVersion version) => VersionUpdates.Add((folder, version));
    public void Unregister() => throw new NotSupportedException();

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
