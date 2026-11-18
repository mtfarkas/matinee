namespace Matinee.Mpv;

/// <summary>A libmpv call failed. <see cref="Error"/> is mpv's negative error code; the message has mpv's text.</summary>
public sealed class MpvException(string message, int error) : Exception(message)
{
    public int Error { get; } = error;
}
