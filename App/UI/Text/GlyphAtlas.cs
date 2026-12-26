using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;

namespace ValveResourceFormat.UI.Text;

/// <summary>Packs glyphs into a square texture, which the renderer creates and updates from <see cref="Uploads"/>.</summary>
public sealed class GlyphAtlas
{
    private const int FirstSize = 1024;

    /// <summary>Unit of the row heights in pixels, so that glyphs of similar height share a row.</summary>
    private const int HeightStep = 4;

    /// <summary>Row of glyphs from the left edge.</summary>
    /// <param name="Top">Upper edge.</param>
    /// <param name="Height">Height of the row.</param>
    /// <param name="Right">Left edge of the free space.</param>
    private readonly record struct Row(int Top, int Height, int Right);

    private readonly List<Row> Rows = [];
    private readonly List<AtlasUpload> NewUploads = [];

    /// <summary>Upper edge of the space below all rows.</summary>
    private int Bottom;

    /// <summary>Width and height of the texture in pixels.</summary>
    public int Size { get; private set; } = FirstSize;

    /// <summary>New glyphs to upload. Create the texture again first when <see cref="Size"/> has changed.</summary>
    public ReadOnlySpan<AtlasUpload> Uploads => CollectionsMarshal.AsSpan(NewUploads);

    internal GlyphAtlas()
    {
    }

    public void ClearUploads() => NewUploads.Clear();

    /// <summary>Sets <see cref="Glyph.AtlasPlace"/>, or returns false when the atlas is full.</summary>
    internal bool TryAdd(Glyph glyph)
    {
        var image = glyph.Image!;

        if (FindPlace(image.Bounds.Size) is not { } place)
        {
            return false;
        }

        glyph.AtlasPlace = place;
        NewUploads.Add(new AtlasUpload(new Rectangle(place, image.Bounds.Size), image.Pixels));
        return true;
    }

    private Point? FindPlace(Size size)
    {
        var rowHeight = (size.Height + HeightStep - 1) / HeightStep * HeightStep;

        for (var i = 0; i < Rows.Count; i++)
        {
            var row = Rows[i];

            if (row.Height == rowHeight && row.Right + size.Width <= Size)
            {
                Rows[i] = row with { Right = row.Right + size.Width };
                return new Point(row.Right, row.Top);
            }
        }

        if (Bottom + rowHeight > Size || size.Width > Size)
        {
            return null;
        }

        var place = new Point(0, Bottom);
        Rows.Add(new Row(Bottom, rowHeight, size.Width));
        Bottom += rowHeight;
        return place;
    }

    /// <summary>Places only the given glyphs again, and grows until they fill at most half of the space.</summary>
    internal void Repack(IReadOnlyCollection<Glyph> glyphs)
    {
        var usedPixels = glyphs.Sum(static glyph => (long)glyph.Image!.Bounds.Width * glyph.Image.Bounds.Height);

        while (usedPixels * 2 > (long)Size * Size)
        {
            Size *= 2;
        }

        while (!TryRepack(glyphs))
        {
            Size *= 2;
        }
    }

    private bool TryRepack(IReadOnlyCollection<Glyph> glyphs)
    {
        Rows.Clear();
        NewUploads.Clear();
        Bottom = 0;

        foreach (var glyph in glyphs)
        {
            if (!TryAdd(glyph))
            {
                return false;
            }
        }

        return true;
    }
}
