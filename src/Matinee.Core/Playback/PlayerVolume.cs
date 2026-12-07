namespace Matinee.Core.Playback;

/// <summary>The player's volume range, in percent. Above 100 is software gain (like VLC's boost) and can clip.</summary>
public static class PlayerVolume
{
    public const int Max = 150;

    /// <summary>Unamplified volume: what a reset goes back to, and where a drag sticks.</summary>
    public const int Normal = 100;

    /// <summary>How far from <see cref="Normal"/> a dragged volume still lands on it.</summary>
    public const int SnapRange = 3;

    public const int StepSize = 5;

    /// <summary>The next multiple of <see cref="StepSize"/> up (<paramref name="direction"/> &gt; 0) or down, so steps
    /// from an odd volume land back on the grid (97 up is 100, not 102). Clamped to 0–<see cref="Max"/>.</summary>
    public static int Step(int volume, int direction)
    {
        var next = direction > 0
            ? (volume / StepSize + 1) * StepSize
            : (volume + StepSize - 1) / StepSize * StepSize - StepSize;
        return Math.Clamp(next, 0, Max);
    }

    /// <summary><see cref="Normal"/> when <paramref name="volume"/> is within <see cref="SnapRange"/> of it, else as is.</summary>
    public static int SnapToNormal(int volume) => Math.Abs(volume - Normal) <= SnapRange ? Normal : volume;
}
