using System.Drawing;
using SkiaSharp;

namespace ValveResourceFormat.UI.Drawing;

/// <summary>Opaque color as hue, saturation and value. Unlike <see cref="Color"/>, a gray also has a hue.</summary>
/// <param name="Hue">Part of a turn, where 0 and 1 are red.</param>
/// <param name="Saturation">From 0 for a gray to 1.</param>
/// <param name="Value">From 0 for black to 1.</param>
public readonly record struct HsvColor(float Hue, float Saturation, float Value)
{
    /// <summary>Number of equal hue ranges in which only one channel changes.</summary>
    internal const int HueParts = 6;

    /// <summary>Converts a color without its alpha.</summary>
    /// <param name="color">Color to convert.</param>
    /// <param name="hueOfGray">Hue of the result when the color is a gray, which has none.</param>
    public static HsvColor FromColor(Color color, float hueOfGray)
    {
        new SKColor(color.R, color.G, color.B).ToHsv(out var degrees, out var saturation, out var value);
        var hue = saturation > 0 ? degrees / 360 : hueOfGray;

        return new HsvColor(hue, saturation / 100, value / 100);
    }

    /// <summary>Converts to the closest color with 8 bits per channel.</summary>
    public Color ToColor()
    {
        var color = (SKColor)SKColorF.FromHsv(Hue * 360, Saturation * 100, Value * 100);
        return Color.FromArgb(color.Red, color.Green, color.Blue);
    }

    /// <summary>Gets the color of a hue with full saturation and value.</summary>
    internal static Color GetPureColor(float hue) => new HsvColor(hue, 1, 1).ToColor();

    /// <summary>Gets one of the three numbers.</summary>
    public float Get(HsvPart part) => part switch
    {
        HsvPart.Hue => Hue,
        HsvPart.Saturation => Saturation,
        _ => Value,
    };

    /// <summary>Replaces one of the three numbers.</summary>
    public HsvColor With(HsvPart part, float number) => part switch
    {
        HsvPart.Hue => this with { Hue = number },
        HsvPart.Saturation => this with { Saturation = number },
        _ => this with { Value = number },
    };
}
