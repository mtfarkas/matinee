namespace Matinee.Core.Trickplay;

/// <summary>One preview frame: 32-bit BGRX rows, top row first, <see cref="Stride"/> bytes apart.</summary>
public sealed record VideoFrame(TimeSpan Position, int Width, int Height, int Stride, byte[] Bgra);
