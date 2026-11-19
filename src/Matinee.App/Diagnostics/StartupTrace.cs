using System.Diagnostics;

namespace Matinee.App.Diagnostics;

/// <summary>
/// Opt-in startup timing (MATINEE_TRACE=1, or --perf-probe): named marks measured from process start. At
/// "home-interactive" the marks go to <c>trace.log</c> in the data directory. Only names and milliseconds: no server,
/// no user, no token.
/// </summary>
public static class StartupTrace
{
    private static readonly Lock Gate = new();
    private static readonly List<(string Name, TimeSpan Elapsed)> List = [];
    private static readonly DateTime ProcessStart = Process.GetCurrentProcess().StartTime;
    private static bool _homeRaised;

    /// <summary>Set by <c>Program.Main</c> when started with <c>--perf-probe</c>.</summary>
    public static bool PerfProbeRequested { get; set; }

    public static bool Enabled => PerfProbeRequested || Environment.GetEnvironmentVariable("MATINEE_TRACE") == "1";

    public static IReadOnlyList<(string Name, TimeSpan Elapsed)> Marks
    {
        get
        {
            lock (Gate) return List.ToList();
        }
    }

    /// <summary>Raised once, when Home is on screen with its cards (the cold-start finish line).</summary>
    public static event Action? HomeInteractive;

    /// <summary>Records the time since process start under <paramref name="name"/>; later marks of the same name are ignored.</summary>
    public static void Mark(string name)
    {
        var elapsed = DateTime.Now - ProcessStart;
        lock (Gate)
        {
            if (List.Exists(m => m.Name == name)) return;
            List.Add((name, elapsed));
        }
    }

    public static void MarkHomeInteractive()
    {
        Mark("home-interactive");
        lock (Gate)
        {
            if (_homeRaised) return;
            _homeRaised = true;
        }
        HomeInteractive?.Invoke();
    }

    /// <summary>"main 41 ms", one line per mark.</summary>
    public static string Format() =>
        string.Join("\n", Marks.Select(m => $"{m.Name} {(int)Math.Round(m.Elapsed.TotalMilliseconds)} ms"));

    public static void WriteIfEnabled(string dataDirectory)
    {
        if (!Enabled) return;
        try
        {
            Directory.CreateDirectory(dataDirectory);
            File.WriteAllText(Path.Combine(dataDirectory, "trace.log"), Format() + "\n");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Diagnostics only.
        }
    }

    /// <summary>Tests: start over.</summary>
    internal static void Reset()
    {
        lock (Gate)
        {
            List.Clear();
            _homeRaised = false;
        }
    }
}
