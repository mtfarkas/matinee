using System.Text;
using Matinee.Update;
using Matinee.Updater.Windows;

namespace Matinee.Updater.Tests;

public sealed class CommandLineTests
{
    public static TheoryData<string> Values => new()
    {
        "swap",
        @"C:\Users\Zoë Smith\My Matinee",
        @"C:\Program Files\Matinee\",
        @"C:\Program Files\Matinee\\",
        "say \"hi\" to me",
        "\"",
        "a\\\"b",
        "trailing\\\\",
        "",
        "tab\there",
        @"D:\Apps\Zoë's Matinee",
        "日本語 フォルダ",
    };

    [Theory]
    [MemberData(nameof(Values))]
    public void EachValueRoundTrips(string value)
    {
        var line = CommandLine.Join(["first", value, "last"]);

        Assert.Equal(["first", value, "last"], ReferenceParse(line));
    }

    [Fact]
    public void UpdaterArgumentsRoundTripAndParse()
    {
        var args = new UpdaterArgs(UpdaterMode.Swap, Install: @"C:\Users\Zoë Smith\My Matinee",
            Package: @"C:\Users\Zoë Smith\AppData\Local\Temp\x\package.zip", Manifest: @"C:\t\release.json",
            Signature: @"C:\t\release.json.sig", ResultFile: @"C:\Temp dir\");

        var parsed = ReferenceParse(CommandLine.Join(args.ToArgs()));

        Assert.Equal(args.ToArgs(), parsed);
        Assert.Equal(args, UpdaterArgs.Parse(parsed));
    }

    [Fact]
    public void PlainValuesAreNotQuoted() => Assert.Equal(@"swap --install C:\Matinee", CommandLine.Join(["swap", "--install", @"C:\Matinee"]));

    [Fact]
    public void AnEmptyValueIsAPairOfQuotes() => Assert.Equal("a \"\" b", CommandLine.Join(["a", "", "b"]));

    [Fact]
    public void ATrailingBackslashIsDoubledInsideQuotes() =>
        Assert.Equal("\"C:\\Program Files\\Matinee\\\\\"", CommandLine.Quote(@"C:\Program Files\Matinee\"));

    [Theory]
    [InlineData(@"C:\Apps\Matinee", "\"C:\\Apps\\Matinee\"")]
    [InlineData(@"D:\", "\"D:\\\\\"")]
    public void AlwaysQuotedValuesStillRoundTrip(string value, string expected)
    {
        Assert.Equal(expected, CommandLine.Quote(value, always: true));
        Assert.Equal([value], ReferenceParse(expected));
    }

    [Fact]
    public void AQuoteIsEscaped() => Assert.Equal("\"say \\\"hi\\\"\"", CommandLine.Quote("say \"hi\""));

    /// <summary>
    /// The arguments after the program name, split as <c>CommandLineToArgvW</c> does: whitespace separates arguments
    /// outside quotes; 2n backslashes before a quote are n backslashes and the quote toggles quoting; 2n+1 backslashes
    /// before a quote are n backslashes and a literal quote; backslashes not before a quote are literal; inside quotes,
    /// <c>""</c> is a literal quote.
    /// </summary>
    private static List<string> ReferenceParse(string line)
    {
        var args = new List<string>();
        var i = 0;
        while (true)
        {
            while (i < line.Length && line[i] is ' ' or '\t') i++;
            if (i >= line.Length) return args;

            var current = new StringBuilder();
            var quoted = false;
            while (i < line.Length && (quoted || line[i] is not (' ' or '\t')))
            {
                if (line[i] == '\\')
                {
                    var n = 0;
                    while (i < line.Length && line[i] == '\\')
                    {
                        n++;
                        i++;
                    }
                    if (i < line.Length && line[i] == '"')
                    {
                        current.Append('\\', n / 2);
                        if (n % 2 == 1)
                        {
                            current.Append('"');
                            i++;
                        }
                    }
                    else
                    {
                        current.Append('\\', n);
                    }
                }
                else if (line[i] == '"')
                {
                    if (quoted && i + 1 < line.Length && line[i + 1] == '"')
                    {
                        current.Append('"');
                        i += 2;
                    }
                    else
                    {
                        quoted = !quoted;
                        i++;
                    }
                }
                else
                {
                    current.Append(line[i]);
                    i++;
                }
            }
            args.Add(current.ToString());
        }
    }
}
