using System.Drawing;
using System.Threading;
using Source2Viewer.UI.Core;

namespace Source2Viewer.UI.Drawing;

/// <summary>Colors and sizes of the UI. The two themes differ only in the colors.</summary>
public sealed class Theme
{
    public static Theme Dark { get; } = new()
    {
        App = Color.FromArgb(22, 25, 32),
        AppMiddle = Color.FromArgb(34, 39, 51),

        Border = Color.FromArgb(51, 57, 74),

        Contrast = Color.White,

        ControlBoxHighlight = Color.FromArgb(67, 67, 67),
        ControlBoxHighlightCloseButton = Color.FromArgb(240, 20, 20),

        HoverAccent = Color.FromArgb(0, 66, 151),
        Accent = Color.FromArgb(99, 161, 255),

        FrameLine = Color.FromArgb(83, 92, 119),
        HoveredFrameLine = Color.FromArgb(0, 95, 223),
        PressedFrameLine = Color.FromArgb(130, 180, 255),
        DisabledFrameLine = Color.FromArgb(64, 71, 91),

        DisabledButton = Color.FromArgb(28, 31, 40),
        DisabledButtonText = Color.FromArgb(136, 136, 136),
    };

    public static Theme Light { get; } = new()
    {
        App = Color.FromArgb(218, 218, 218),
        AppMiddle = Color.FromArgb(236, 236, 236),

        Border = Color.FromArgb(188, 188, 188),

        Contrast = Color.Black,

        ControlBoxHighlight = Color.FromArgb(170, 170, 170),
        ControlBoxHighlightCloseButton = Color.FromArgb(240, 20, 20),

        HoverAccent = Color.FromArgb(140, 191, 255),
        Accent = Color.FromArgb(99, 161, 255),

        FrameLine = Color.FromArgb(124, 124, 124),
        HoveredFrameLine = Color.FromArgb(6, 118, 255),
        PressedFrameLine = Color.FromArgb(0, 94, 234),
        DisabledFrameLine = Color.FromArgb(137, 137, 137),

        DisabledButton = Color.FromArgb(208, 208, 208),
        DisabledButtonText = Color.FromArgb(76, 76, 76),
    };

    // Declared after Light, because static members are initialized in this order
    /// <summary>Theme of all windows, read from any thread. Set on the UI thread once that thread runs.</summary>
    public static Theme Current
    {
        get => Volatile.Read(ref field);
        set => Volatile.Write(ref field, value);
    } = Light;

    /// <summary>For background elements like the window itself and titlebars.</summary>
    public required Color App { get; init; }

    /// <summary>For elements which need to stand out from the background.</summary>
    public required Color AppMiddle { get; init; }

    /// <summary>For borders meant to visually separate parts of the interface, and for buttons.</summary>
    public required Color Border { get; init; }

    /// <summary>For any element which needs contrast from the background, like text</summary>
    public required Color Contrast { get; init; }

    /// <summary>For hover state of buttons in the control box except close, (_ [] buttons)</summary>
    public required Color ControlBoxHighlight { get; init; }

    /// <summary>For hover state of close button in the control box, (X button)</summary>
    public required Color ControlBoxHighlightCloseButton { get; init; }

    /// <summary>For anything that needs to be accented like hovering over a tab</summary>
    public required Color HoverAccent { get; init; }

    /// <summary>For anything that needs to be accented</summary>
    public required Color Accent { get; init; }

    /// <summary>Line around a button or field.</summary>
    public required Color FrameLine { get; init; }

    /// <summary>Line around a button or field under the pointer.</summary>
    public required Color HoveredFrameLine { get; init; }

    /// <summary>Line around a pressed button.</summary>
    public required Color PressedFrameLine { get; init; }

    /// <summary>Line around a disabled button or field.</summary>
    public required Color DisabledFrameLine { get; init; }

    /// <summary>Fill of a disabled button.</summary>
    public required Color DisabledButton { get; init; }

    /// <summary>Text of a disabled button.</summary>
    public required Color DisabledButtonText { get; init; }

    /// <summary>Space around and between the controls of a page, in pixels at 100% scale.</summary>
    internal const int Spacing = 8;

    /// <summary>Corner radius of buttons and fields, in pixels at 100% scale.</summary>
    internal const int FrameRadius = 5;

    /// <summary>Distance from the edge of a button to the focus ring, in pixels at 100% scale.</summary>
    internal const int FocusRingInset = 2;

    /// <summary>Space between the edge and the content of buttons and fields, in pixels at 100% scale.</summary>
    internal static readonly Edges FramePadding = new(Left: 8, Top: 5, Right: 8, Bottom: 5);

    /// <summary>Gets the font size in points.</summary>
    internal static float GetFontSize(TextSize size) => size switch
    {
        TextSize.Small => 9,
        _ => 10,
    };
}
