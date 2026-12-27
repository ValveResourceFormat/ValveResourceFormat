using System.Drawing;
using System.Threading;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.UI.Drawing;

/// <summary>Colors and sizes of the UI. The two themes differ only in the colors.</summary>
public sealed class Theme
{
    public static Theme Dark { get; } = new()
    {
        App = Color.FromArgb(22, 25, 32),
        AppMiddle = Color.FromArgb(34, 39, 51),
        AppSoft = Color.FromArgb(44, 49, 61),

        Border = Color.FromArgb(51, 57, 74),

        Contrast = Color.White,
        ContrastSoft = Color.FromArgb(158, 159, 164),

        ControlBoxHighlight = Color.FromArgb(67, 67, 67),
        ControlBoxHighlightCloseButton = Color.FromArgb(240, 20, 20),

        HoverAccent = Color.FromArgb(0, 66, 151),
        Accent = Color.FromArgb(99, 161, 255),

        FrameLine = Color.FromArgb(83, 92, 119),
        HoveredFrameLine = Color.FromArgb(0, 95, 223),
        PressedFrameLine = Color.FromArgb(130, 180, 255),
        FocusedFrameLine = Color.FromArgb(130, 180, 255),
        DisabledFrameLine = Color.FromArgb(64, 71, 91),

        DisabledButton = Color.FromArgb(28, 31, 40),
        DisabledButtonText = Color.FromArgb(136, 136, 136),

        Placeholder = Color.FromArgb(150, 150, 150),

        SelectedTabCloseButton = Color.FromArgb(68, 79, 102),
        HoveredTabCloseButton = Color.FromArgb(0, 95, 223),

        ScrollTrack = Color.FromArgb(23, 23, 23),
        ScrollThumb = Color.FromArgb(149, 149, 149),

        Tooltip = Color.FromArgb(43, 43, 43),
        TooltipLine = Color.FromArgb(118, 118, 118),
        TooltipText = Color.White,
    };

    public static Theme Light { get; } = new()
    {
        App = Color.FromArgb(218, 218, 218),
        AppMiddle = Color.FromArgb(236, 236, 236),
        AppSoft = Color.FromArgb(251, 251, 251),

        Border = Color.FromArgb(188, 188, 188),

        Contrast = Color.Black,
        ContrastSoft = Color.FromArgb(80, 80, 80),

        ControlBoxHighlight = Color.FromArgb(170, 170, 170),
        ControlBoxHighlightCloseButton = Color.FromArgb(240, 20, 20),

        HoverAccent = Color.FromArgb(140, 191, 255),
        Accent = Color.FromArgb(99, 161, 255),

        FrameLine = Color.FromArgb(124, 124, 124),
        HoveredFrameLine = Color.FromArgb(6, 118, 255),
        PressedFrameLine = Color.FromArgb(0, 94, 234),
        FocusedFrameLine = Color.FromArgb(0, 94, 234),
        DisabledFrameLine = Color.FromArgb(137, 137, 137),

        DisabledButton = Color.FromArgb(208, 208, 208),
        DisabledButtonText = Color.FromArgb(76, 76, 76),

        Placeholder = Color.FromArgb(109, 109, 109),

        SelectedTabCloseButton = Color.FromArgb(156, 156, 156),
        HoveredTabCloseButton = Color.FromArgb(6, 118, 255),

        ScrollTrack = Color.FromArgb(240, 240, 240),
        ScrollThumb = Color.FromArgb(133, 133, 133),

        Tooltip = Color.FromArgb(249, 249, 249),
        TooltipLine = Color.FromArgb(229, 229, 229),
        TooltipText = Color.FromArgb(87, 87, 87),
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

    /// <summary>For elements which need to sit between <see cref="AppMiddle"/> and the foreground, standing out most from the background.</summary>
    public required Color AppSoft { get; init; }

    /// <summary>For borders meant to visually separate parts of the interface, and for buttons.</summary>
    public required Color Border { get; init; }

    /// <summary>For any element which needs contrast from the background, like text</summary>
    public required Color Contrast { get; init; }

    /// <summary>For text that stands out less, such as in a disabled field.</summary>
    public required Color ContrastSoft { get; init; }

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

    /// <summary>Line around a button or field with the focus. A shade of <see cref="Accent"/> that stands out from the background.</summary>
    public required Color FocusedFrameLine { get; init; }

    /// <summary>Outline around the line of a button or field with the focus.</summary>
    public Color FocusOutline => Color.FromArgb(128, Accent);

    /// <summary>Line around a disabled button or field.</summary>
    public required Color DisabledFrameLine { get; init; }

    /// <summary>Fill of a disabled button.</summary>
    public required Color DisabledButton { get; init; }

    /// <summary>Text of a disabled button.</summary>
    public required Color DisabledButtonText { get; init; }

    /// <summary>Text in an empty field.</summary>
    public required Color Placeholder { get; init; }

    /// <summary>Circle behind a close button under the pointer, on the selected tab.</summary>
    public required Color SelectedTabCloseButton { get; init; }

    /// <summary>Circle behind a close button under the pointer, on any other tab.</summary>
    public required Color HoveredTabCloseButton { get; init; }

    /// <summary>Background of a scrollbar.</summary>
    public required Color ScrollTrack { get; init; }

    /// <summary>Part of a scrollbar that can be dragged.</summary>
    public required Color ScrollThumb { get; init; }

    /// <summary>Background of a tooltip.</summary>
    public required Color Tooltip { get; init; }

    /// <summary>Line around a tooltip.</summary>
    public required Color TooltipLine { get; init; }

    public required Color TooltipText { get; init; }

    /// <summary>Soft shadow around a popup.</summary>
    internal static Color Shadow => Color.FromArgb(96, Color.Black);

    /// <summary>Distance that the shadow reaches beyond a popup, in pixels at 100% scale.</summary>
    internal const int ShadowWidth = 12;

    /// <summary>Distance that the shadow is moved down, in pixels at 100% scale.</summary>
    internal const int ShadowOffset = 4;

    /// <summary>Corner radius of menus and tabs, in pixels at 100% scale.</summary>
    internal const int LargeRadius = 8;

    /// <summary>Space around and between the controls of a page and the parts of a menu, in pixels at 100% scale.</summary>
    internal const int Spacing = 8;

    /// <summary>Space around and between the parts of a small control, such as a tab, in pixels at 100% scale.</summary>
    internal const int SmallSpacing = 4;

    /// <summary>Space around the items of a menu or tab bar, in pixels at 100% scale.</summary>
    internal const int ThinSpacing = 2;

    /// <summary>Width and height of the icons in menus and tabs, in pixels at 100% scale.</summary>
    internal const int IconSize = 24;

    /// <summary>Width of a scrollbar, in pixels at 100% scale.</summary>
    internal const int ScrollbarWidth = 17;

    /// <summary>Space below and right of the pointer position that the arrow covers, in pixels at 100% scale.</summary>
    internal const int PointerSize = 20;

    /// <summary>Width at which a text beside the pointer wraps or is cut, in pixels at 100% scale.</summary>
    internal const int LargestHintWidth = 400;

    /// <summary>Corner radius of buttons and fields, in pixels at 100% scale.</summary>
    internal const int FrameRadius = 5;

    /// <summary>Width of the focus outline, in pixels at 100% scale.</summary>
    internal const int FocusOutlineWidth = 3;

    /// <summary>Space between the edge and the content of buttons and fields, in pixels at 100% scale.</summary>
    internal static readonly Edges FramePadding = new(Left: Spacing, Top: 5, Right: Spacing, Bottom: 5);

    /// <summary>Mixes an opaque color with another one.</summary>
    /// <param name="color">Color to change.</param>
    /// <param name="other">Color to mix in.</param>
    /// <param name="amount">Part of <paramref name="other"/>, from 0 to 1.</param>
    internal static Color Mix(Color color, Color other, float amount)
    {
        return Color.FromArgb(MixChannel(color.R, other.R), MixChannel(color.G, other.G), MixChannel(color.B, other.B));

        int MixChannel(byte channel, byte otherChannel) => (int)MathF.Round(float.Lerp(channel, otherChannel, amount));
    }

    /// <summary>Gets the font size in points.</summary>
    internal static float GetFontSize(TextSize size) => size switch
    {
        TextSize.Small => 9,
        _ => 10,
    };
}
