using ValveResourceFormat.CompiledShader;

namespace ValveResourceFormat.App.Viewers;

/// <summary>Channels of a texture that the view shows, as an item of a dropdown.</summary>
/// <param name="Name">Text of the item.</param>
/// <param name="Channels">Channels to show. Any but <see cref="ChannelMapping.RGBA"/> are opaque.</param>
/// <param name="ImageCount">Number of images beside each other: 2 for colors and alpha, 4 for each channel, or 1.</param>
internal sealed record ChannelChoice(string Name, ChannelMapping Channels, int ImageCount = 1)
{
    /// <summary>Opaque colors.</summary>
    public static readonly ChannelChoice Opaque = new("RGB (Opaque)", ChannelMapping.RGB);

    /// <summary>Colors over a checkerboard.</summary>
    public static readonly ChannelChoice Transparent = new("RGBA (Transparent)", ChannelMapping.RGBA);

    public static readonly ChannelChoice[] All =
    [
        new("Red", ChannelMapping.R),
        new("Green", ChannelMapping.G),
        new("Blue", ChannelMapping.B),
        Opaque,
        Transparent,
        new("Alpha", ChannelMapping.A),
        new("RGB | A (Separate channels)", ChannelMapping.RGBA, ImageCount: 2),
        new("R | G | B | A (Separate channels)", ChannelMapping.RGBA, ImageCount: 4),
    ];

    /// <summary>Values of <see cref="Name"/> in the order of <see cref="All"/>.</summary>
    public static readonly string[] Names = Array.ConvertAll(All, static choice => choice.Name);
}
