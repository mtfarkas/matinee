using System.Text;

namespace Matinee.Updater.Windows;

/// <summary>
/// Joins arguments into one command-line string that Windows splits back into exactly the same arguments
/// (<c>CommandLineToArgvW</c> rules, which the .NET runtime follows too). Needed where only a single string can be
/// passed: <c>ShellExecuteEx</c> with <c>runas</c>.
/// </summary>
internal static class CommandLine
{
    public static string Join(IEnumerable<string> args) => string.Join(' ', args.Select(a => Quote(a)));

    /// <summary>
    /// The argument as is when it has no whitespace or quotes, otherwise in quotes: a quote becomes <c>\"</c>, the
    /// backslashes right before a quote or the closing quote are doubled, and other backslashes stay as they are.
    /// <paramref name="always"/> quotes every argument (the installed-apps entry's uninstall command).
    /// </summary>
    public static string Quote(string arg, bool always = false)
    {
        if (!always && arg.Length > 0 && arg.IndexOfAny([' ', '\t', '\n', '\v', '"']) < 0) return arg;

        var quoted = new StringBuilder(arg.Length + 2).Append('"');
        var backslashes = 0;
        foreach (var c in arg)
        {
            if (c == '\\')
            {
                backslashes++;
                continue;
            }
            if (c == '"')
            {
                quoted.Append('\\', 2 * backslashes + 1).Append('"');
            }
            else
            {
                quoted.Append('\\', backslashes).Append(c);
            }
            backslashes = 0;
        }
        return quoted.Append('\\', 2 * backslashes).Append('"').ToString();
    }
}
