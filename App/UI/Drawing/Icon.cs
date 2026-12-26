using System.IO;

namespace Source2Viewer.UI.Drawing;

/// <summary>Icon from an SVG file, rasterized at the size in pixels at which the icon shows.</summary>
/// <param name="openFile">Callback that opens the file, called on any thread.</param>
/// <param name="openLightFile">Callback that opens another file for <see cref="Theme.Light"/>, or null to use the same one.</param>
/// <param name="hasOneColor">Whether the icon takes the color of the text beside it, instead of the colors in the file.</param>
public sealed class Icon(Func<Stream> openFile, Func<Stream>? openLightFile = null, bool hasOneColor = false)
{
    private readonly SvgSource DarkPicture = new(openFile, hasOneColor);
    private readonly SvgSource? LightPicture = openLightFile == null ? null : new SvgSource(openLightFile, hasOneColor);

    /// <summary>Picture for the current theme.</summary>
    internal SvgSource Picture => Theme.Current == Theme.Light && LightPicture != null ? LightPicture : DarkPicture;

    /// <summary>Parses the files ahead of the first use, on any thread.</summary>
    public void Parse()
    {
        DarkPicture.Parse();
        LightPicture?.Parse();
    }
}
