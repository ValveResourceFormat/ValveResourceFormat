namespace ValveResourceFormat.App.Viewers;

/// <summary>Speed of a sprite sheet, as the place of a knob that stays when the unit changes.</summary>
/// <param name="Part">Part of <see cref="LargestRate"/>, from 0 to 1.</param>
/// <param name="IsInFrames">Whether the unit is frames per second, or else passes of the whole sequence per second.</param>
internal readonly record struct SpriteSpeed(float Part, bool IsInFrames)
{
    /// <summary>Rate at the right end of the slider.</summary>
    public float LargestRate => IsInFrames ? 60f : 4f;

    /// <summary>Frames or passes per second. Frames count as long as their time in the file is 1.</summary>
    public float Rate => Part * LargestRate;
}
