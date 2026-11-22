namespace Matinee.Mpv;

/// <summary>mpv's video output couldn't be set up (no OpenGL, or the render context failed).</summary>
public sealed class VideoOutputException(string message) : Exception(message);
