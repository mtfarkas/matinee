using System.Globalization;

namespace Matinee.Update;

/// <summary>What the updater exe was started to do. <c>Swap</c>, <c>Rollback</c> and <c>RemoveFiles</c> are the elevated helper steps.</summary>
public enum UpdaterMode { Update, Swap, Rollback, RemoveFiles, Uninstall, Setup }

/// <summary>
/// The command line handed to the updater exe (and from it to its elevated copy). Each value is its own list item for
/// <c>ProcessStartInfo.ArgumentList</c>, so paths with spaces or non-ASCII characters need no quoting.
/// </summary>
public sealed record UpdaterArgs(
    UpdaterMode Mode,
    string? Install = null,
    string? Package = null,
    string? Manifest = null,
    string? Signature = null,
    int? Pid = null,
    string? OldFolder = null,
    string? ResultFile = null)
{
    private static readonly (string Verb, UpdaterMode Mode, string[] Required)[] Modes =
    [
        ("update", UpdaterMode.Update, ["--install", "--package", "--manifest", "--signature", "--pid"]),
        ("swap", UpdaterMode.Swap, ["--install", "--package", "--manifest", "--signature", "--result"]),
        ("rollback", UpdaterMode.Rollback, ["--install", "--old", "--result"]),
        ("remove-files", UpdaterMode.RemoveFiles, ["--install"]),
        ("uninstall", UpdaterMode.Uninstall, ["--install"]),
    ];

    private static readonly string[] Options =
        ["--install", "--package", "--manifest", "--signature", "--pid", "--old", "--result"];

    public IReadOnlyList<string> ToArgs()
    {
        if (Mode == UpdaterMode.Setup) return [];
        var list = new List<string> { Modes.First(m => m.Mode == Mode).Verb };
        Add(list, "--install", Install);
        Add(list, "--package", Package);
        Add(list, "--manifest", Manifest);
        Add(list, "--signature", Signature);
        Add(list, "--pid", Pid?.ToString(CultureInfo.InvariantCulture));
        Add(list, "--old", OldFolder);
        Add(list, "--result", ResultFile);
        return list;
    }

    private static void Add(List<string> list, string option, string? value)
    {
        if (value is null) return;
        list.Add(option);
        list.Add(value);
    }

    /// <summary>Parses a command line; no arguments means <see cref="UpdaterMode.Setup"/>. Throws <see cref="ArgumentException"/> if it is malformed.</summary>
    public static UpdaterArgs Parse(IReadOnlyList<string> args)
    {
        if (args.Count == 0) return new UpdaterArgs(UpdaterMode.Setup);

        var verb = Modes.FirstOrDefault(m => m.Verb == args[0]);
        if (verb.Verb is null) throw new ArgumentException($"Unknown mode '{args[0]}'.", nameof(args));

        var values = new Dictionary<string, string>();
        for (var i = 1; i < args.Count; i += 2)
        {
            var option = args[i];
            if (Array.IndexOf(Options, option) < 0)
                throw new ArgumentException($"Unknown option '{option}'.", nameof(args));
            if (i + 1 >= args.Count)
                throw new ArgumentException($"Option '{option}' has no value.", nameof(args));
            if (!values.TryAdd(option, args[i + 1]))
                throw new ArgumentException($"Option '{option}' is given twice.", nameof(args));
        }

        foreach (var required in verb.Required)
            if (!values.ContainsKey(required))
                throw new ArgumentException($"'{verb.Verb}' needs {required}.", nameof(args));

        int? pid = null;
        if (values.TryGetValue("--pid", out var pidText))
        {
            if (!int.TryParse(pidText, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed))
                throw new ArgumentException("--pid must be a non-negative integer.", nameof(args));
            pid = parsed;
        }

        return new UpdaterArgs(verb.Mode,
            Install: values.GetValueOrDefault("--install"),
            Package: values.GetValueOrDefault("--package"),
            Manifest: values.GetValueOrDefault("--manifest"),
            Signature: values.GetValueOrDefault("--signature"),
            Pid: pid,
            OldFolder: values.GetValueOrDefault("--old"),
            ResultFile: values.GetValueOrDefault("--result"));
    }
}
