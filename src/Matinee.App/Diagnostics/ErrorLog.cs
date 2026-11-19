using System.Globalization;
using System.Text;
using Matinee.Mpv;

namespace Matinee.App.Diagnostics;

/// <summary>
/// Unexpected errors, playback failures and mpv's warnings, in <c>{directory}/matinee.log</c>, for a bug report. Always
/// on, local only (nothing is ever sent), every line redacted (<see cref="MpvLog.Redact"/>), and capped: past
/// <c>capacityBytes</c> the file becomes <c>matinee.1.log</c> (replacing the older one) and a new one starts. No handle
/// stays open, so the user can open or delete it any time. Writing never throws: logging must not take the app down.
/// </summary>
public sealed class ErrorLog(string directory, TimeProvider time, long capacityBytes = 1024 * 1024)
{
    private readonly Lock _gate = new();

    public string FilePath { get; } = Path.Combine(directory, "matinee.log");

    private string PreviousPath => Path.Combine(directory, "matinee.1.log");

    /// <summary>One entry: <c>2026-11-19T12:00:00.000Z [category] text</c>, further lines indented by two spaces.</summary>
    public void Write(string category, string message)
    {
        var stamp = time.GetUtcNow().UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);
        var entry = new StringBuilder();
        var first = true;
        foreach (var raw in message.Split('\n'))
        {
            var line = MpvLog.Redact(raw.TrimEnd('\r'));
            entry.Append(first ? $"{stamp} [{category}] " : "  ").Append(line).Append(Environment.NewLine);
            first = false;
        }
        Append(entry.ToString());
    }

    /// <summary>The exception's type and message, its inner exceptions and its stack (<see cref="Exception.ToString"/>).</summary>
    public void Write(string category, Exception error) => Write(category, error.ToString());

    private void Append(string entry)
    {
        lock (_gate)
        {
            try
            {
                Directory.CreateDirectory(directory);
                var size = new FileInfo(FilePath) is { Exists: true } current ? current.Length : 0;
                if (size > 0 && size + Encoding.UTF8.GetByteCount(entry) > capacityBytes)
                    File.Move(FilePath, PreviousPath, overwrite: true);
                File.AppendAllText(FilePath, entry, Encoding.UTF8);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // A full disk, a read-only folder, the file open elsewhere: the entry is lost, the app carries on.
            }
        }
    }
}
