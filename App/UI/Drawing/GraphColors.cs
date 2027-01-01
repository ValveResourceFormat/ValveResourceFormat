using System.Drawing;

namespace ValveResourceFormat.UI.Drawing;

/// <summary>Colors that only the graphs in a <see cref="Theme"/> have. Canvas, cards, texts and selection take those of the theme.</summary>
public sealed class GraphColors
{
    internal static GraphColors Dark { get; } = new()
    {
        NodeOutline = Color.FromArgb(38, Color.White),
        HeaderText = Color.FromArgb(233, 235, 239),
        HeaderTextSoft = Color.FromArgb(200, 233, 235, 239),
        HoveredNodeOutline = Color.FromArgb(110, Color.White),
        Shadow = Color.FromArgb(110, Color.Black),
        Message = Color.FromArgb(99, 161, 255),
        WireUnderlay = Color.FromArgb(90, Color.Black),
        SocketOutline = Color.FromArgb(220, 15, 17, 22),
        Hues =
        [
            new(Color.FromArgb(158, 162, 171), Color.FromArgb(97, 100, 108)), // Neutral
            new(Color.FromArgb(115, 149, 172), Color.FromArgb(74, 98, 115)), // Slate
            new(Color.FromArgb(212, 108, 131), Color.FromArgb(150, 58, 79)), // Maroon
            new(Color.FromArgb(233, 80, 80), Color.FromArgb(163, 40, 40)), // Red
            new(Color.FromArgb(235, 115, 45), Color.FromArgb(152, 76, 30)), // Orange
            new(Color.FromArgb(231, 186, 74), Color.FromArgb(126, 96, 4)), // Amber
            new(Color.FromArgb(202, 202, 60), Color.FromArgb(103, 104, 25)), // Olive
            new(Color.FromArgb(108, 222, 138), Color.FromArgb(0, 117, 43)), // Green
            new(Color.FromArgb(38, 209, 157), Color.FromArgb(22, 114, 86)), // Emerald
            new(Color.FromArgb(70, 199, 199), Color.FromArgb(32, 111, 111)), // Teal
            new(Color.FromArgb(76, 188, 235), Color.FromArgb(0, 109, 144)), // Cyan
            new(Color.FromArgb(99, 161, 255), Color.FromArgb(24, 90, 192)), // Blue
            new(Color.FromArgb(135, 135, 238), Color.FromArgb(44, 44, 172)), // Indigo
            new(Color.FromArgb(172, 115, 230), Color.FromArgb(108, 50, 168)), // Purple
            new(Color.FromArgb(212, 86, 188), Color.FromArgb(144, 52, 126)), // Magenta
            new(Color.FromArgb(233, 146, 196), Color.FromArgb(166, 52, 118)), // Pink
        ],
    };

    internal static GraphColors Light { get; } = new()
    {
        NodeOutline = Color.FromArgb(38, Color.Black),
        HeaderText = Color.Black,
        HeaderTextSoft = Color.FromArgb(25, 27, 31),
        HoveredNodeOutline = Color.FromArgb(110, Color.Black),
        Shadow = Color.FromArgb(60, Color.Black),
        Message = Color.FromArgb(32, 96, 190),
        WireUnderlay = Color.FromArgb(36, Color.Black),
        SocketOutline = Color.FromArgb(180, 60, 60, 60),
        Hues =
        [
            new(Color.FromArgb(95, 100, 110), Color.FromArgb(192, 196, 204)), // Neutral
            new(Color.FromArgb(52, 102, 134), Color.FromArgb(156, 186, 207)), // Slate
            new(Color.FromArgb(192, 32, 72), Color.FromArgb(240, 148, 168)), // Maroon
            new(Color.FromArgb(220, 24, 24), Color.FromArgb(248, 142, 142)), // Red
            new(Color.FromArgb(222, 88, 0), Color.FromArgb(250, 168, 116)), // Orange
            new(Color.FromArgb(196, 134, 0), Color.FromArgb(246, 206, 118)), // Amber
            new(Color.FromArgb(146, 146, 0), Color.FromArgb(224, 224, 120)), // Olive
            new(Color.FromArgb(0, 164, 58), Color.FromArgb(132, 230, 160)), // Green
            new(Color.FromArgb(0, 166, 112), Color.FromArgb(118, 232, 196)), // Emerald
            new(Color.FromArgb(0, 154, 154), Color.FromArgb(128, 224, 224)), // Teal
            new(Color.FromArgb(0, 134, 194), Color.FromArgb(126, 206, 242)), // Cyan
            new(Color.FromArgb(18, 100, 235), Color.FromArgb(140, 188, 252)), // Blue
            new(Color.FromArgb(78, 78, 224), Color.FromArgb(168, 168, 246)), // Indigo
            new(Color.FromArgb(132, 48, 220), Color.FromArgb(200, 158, 246)), // Purple
            new(Color.FromArgb(190, 20, 152), Color.FromArgb(240, 146, 216)), // Magenta
            new(Color.FromArgb(222, 52, 136), Color.FromArgb(248, 162, 206)), // Pink
        ],
    };

    /// <summary>Line around a node.</summary>
    public required Color NodeOutline { get; init; }

    /// <summary>Line around a node under the pointer.</summary>
    public required Color HoveredNodeOutline { get; init; }

    /// <summary>Title in the header of a node.</summary>
    public required Color HeaderText { get; init; }

    /// <summary>Type at the right of the title.</summary>
    public required Color HeaderTextSoft { get; init; }

    /// <summary>Soft shadow below a node.</summary>
    public required Color Shadow { get; init; }

    /// <summary>Row with a message in place of data.</summary>
    public required Color Message { get; init; }

    /// <summary>Wider line below a wire.</summary>
    public required Color WireUnderlay { get; init; }

    /// <summary>Line around a connected socket.</summary>
    public required Color SocketOutline { get; init; }

    /// <summary>Colors of the hues, in the order of the <c>GraphHue</c> of the library.</summary>
    public required IReadOnlyList<GraphHueColors> Hues { get; init; }
}
