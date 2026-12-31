using System.Drawing;

namespace ValveResourceFormat.UI.Text;

/// <summary>Pixels to copy into the texture of a <see cref="GlyphAtlas"/>.</summary>
/// <param name="Place">Place in the texture.</param>
/// <param name="Pixels">All rows from top to bottom, without space between them.</param>
public readonly record struct AtlasUpload(Rectangle Place, ReadOnlyMemory<byte> Pixels);
