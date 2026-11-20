namespace Matinee.Updater.Windows;

/// <summary>How a flow's message is laid out in a task dialog.</summary>
internal static class MessageText
{
    /// <summary>The first paragraph is the dialog's main instruction; the rest (an error's detail), if any, its content.</summary>
    public static (string Heading, string? Detail) Split(string text)
    {
        var end = text.IndexOf("\n\n", StringComparison.Ordinal);
        return end < 0 ? (text, null) : (text[..end], text[(end + 2)..]);
    }
}
