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

        HoverAccent = Color.FromArgb(0, 66, 151),
        Accent = Color.FromArgb(99, 161, 255),
        Attention = Color.FromArgb(214, 55, 55),

        FrameLine = Color.FromArgb(83, 92, 119),
        HoveredFrameLine = Color.FromArgb(0, 95, 223),
        PressedFrameLine = Color.FromArgb(130, 180, 255),
        FocusedFrameLine = Color.FromArgb(130, 180, 255),
        DisabledFrameLine = Color.FromArgb(64, 71, 91),

        DisabledButton = Color.FromArgb(28, 31, 40),
        DisabledButtonText = Color.FromArgb(136, 136, 136),

        CheckBox = Color.FromArgb(45, 45, 45),
        CheckBoxLine = Color.FromArgb(155, 155, 155),
        HoveredCheckBox = Color.FromArgb(62, 62, 62),
        HoveredCheckBoxLine = Color.FromArgb(143, 143, 143),
        DisabledCheckBoxLine = Color.FromArgb(69, 69, 69),
        DisabledChecked = Color.FromArgb(85, 85, 85),
        DisabledCheckMark = Color.FromArgb(45, 45, 45),

        Placeholder = Color.FromArgb(150, 150, 150),

        HexBytes = Color.FromArgb(31, 31, 31),
        Checkerboard = Color.FromArgb(51, 57, 74),

        LineNumber = Color.FromArgb(150, 150, 150),
        SelectionFill = Color.FromArgb(40, 100, 180),
        Caret = Color.FromArgb(240, 240, 240),
        Syntax = SyntaxColors.Dark,

        SelectedTabCloseButton = Color.FromArgb(68, 79, 102),
        HoveredTabCloseButton = Color.FromArgb(0, 95, 223),

        ScrollThumb = Color.FromArgb(149, 149, 149),
        ColumnLine = Color.FromArgb(67, 71, 81),

        ClosedTreeArrow = Color.FromArgb(217, 217, 217),
        OpenTreeArrow = Color.White,
        HoveredOpenTreeArrow = Color.FromArgb(217, 217, 217),

        Tooltip = Color.FromArgb(43, 43, 43),
        TooltipLine = Color.FromArgb(118, 118, 118),
        TooltipText = Color.White,

        DialogTitle = Color.FromArgb(32, 32, 32),

        Graph = GraphColors.Dark,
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

        HoverAccent = Color.FromArgb(140, 191, 255),
        Accent = Color.FromArgb(99, 161, 255),
        Attention = Color.FromArgb(200, 40, 40),

        FrameLine = Color.FromArgb(124, 124, 124),
        HoveredFrameLine = Color.FromArgb(6, 118, 255),
        PressedFrameLine = Color.FromArgb(0, 94, 234),
        FocusedFrameLine = Color.FromArgb(0, 94, 234),
        DisabledFrameLine = Color.FromArgb(137, 137, 137),

        DisabledButton = Color.FromArgb(208, 208, 208),
        DisabledButtonText = Color.FromArgb(76, 76, 76),

        CheckBox = Color.White,
        CheckBoxLine = Color.FromArgb(160, 160, 160),
        HoveredCheckBox = Color.FromArgb(235, 235, 235),
        HoveredCheckBoxLine = Color.FromArgb(147, 147, 147),
        DisabledCheckBoxLine = Color.FromArgb(208, 208, 208),
        DisabledChecked = Color.FromArgb(192, 192, 192),
        DisabledCheckMark = Color.White,

        Placeholder = Color.FromArgb(109, 109, 109),

        HexBytes = Color.White,
        Checkerboard = Color.FromArgb(236, 236, 236),

        LineNumber = Color.FromArgb(109, 109, 109),
        SelectionFill = Color.FromArgb(0, 120, 212),
        Caret = Color.Black,
        Syntax = SyntaxColors.Light,

        SelectedTabCloseButton = Color.FromArgb(156, 156, 156),
        HoveredTabCloseButton = Color.FromArgb(6, 118, 255),

        ScrollThumb = Color.FromArgb(133, 133, 133),
        ColumnLine = Color.Transparent,

        ClosedTreeArrow = Color.FromArgb(139, 139, 139),
        OpenTreeArrow = Color.FromArgb(27, 27, 27),
        HoveredOpenTreeArrow = Color.FromArgb(106, 106, 106),

        Tooltip = Color.FromArgb(249, 249, 249),
        TooltipLine = Color.FromArgb(229, 229, 229),
        TooltipText = Color.FromArgb(87, 87, 87),

        DialogTitle = Color.FromArgb(243, 243, 243),

        Graph = GraphColors.Light,
    };

    // Declared after Light, because static members are initialized in this order
    /// <summary>Theme of all windows, read from any thread. Set on the UI thread once that thread runs.</summary>
    public static Theme Current
    {
        get => Volatile.Read(ref field);
        set => Volatile.Write(ref field, value);
    } = Light;

    /// <summary>Background of the window and the title bar.</summary>
    public required Color App { get; init; }

    /// <summary>Background that stands out a little from <see cref="App"/>.</summary>
    public required Color AppMiddle { get; init; }

    /// <summary>Background that stands out more than <see cref="AppMiddle"/>.</summary>
    public required Color AppSoft { get; init; }

    /// <summary>Blue background of the list of tasks, which has to be noticed.</summary>
    internal Color TaskBackground => Mix(App, HoverAccent, 0.5f);

    /// <summary>Line above each task, over <see cref="TaskBackground"/>.</summary>
    internal Color TaskLine => Color.FromArgb(48, Contrast);

    /// <summary>Lines between parts of the window, and fill of a button.</summary>
    public required Color Border { get; init; }

    /// <summary>Text and marks on any background.</summary>
    public required Color Contrast { get; init; }

    /// <summary>Text that stands out less, such as in a disabled field.</summary>
    public required Color ContrastSoft { get; init; }

    /// <summary>Fill of a title bar button under the pointer, except for the close button.</summary>
    public required Color ControlBoxHighlight { get; init; }

    /// <summary>Fill of the close button of the title bar under the pointer.</summary>
    internal static Color ControlBoxHighlightCloseButton => Color.FromArgb(240, 20, 20);

    /// <summary>Mark on <see cref="ControlBoxHighlightCloseButton"/>, where black would be hard to see.</summary>
    internal static Color ControlBoxCloseButtonMark => Color.White;

    /// <summary>Fill of a tab or menu item under the pointer, and of a button that is on.</summary>
    public required Color HoverAccent { get; init; }

    /// <summary>Color of what stands out, such as a pressed button or a checked box.</summary>
    public required Color Accent { get; init; }

    /// <summary>Fill of a button that has to be noticed, such as the one for an update.</summary>
    public required Color Attention { get; init; }

    /// <summary>Text on <see cref="Attention"/>.</summary>
    internal static Color AttentionText => Color.White;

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

    /// <summary>Color that an icon on a disabled button is multiplied with, which has 35% opacity.</summary>
    internal static Color DisabledIcon => Color.FromArgb(89, Color.White);

    /// <summary>Fill of an empty check box.</summary>
    public required Color CheckBox { get; init; }

    /// <summary>Line around an empty check box.</summary>
    public required Color CheckBoxLine { get; init; }

    /// <summary><see cref="CheckBox"/> under the pointer or pressed.</summary>
    public required Color HoveredCheckBox { get; init; }

    /// <summary><see cref="CheckBoxLine"/> under the pointer or pressed.</summary>
    public required Color HoveredCheckBoxLine { get; init; }

    /// <summary>Line around an empty check box that is disabled.</summary>
    public required Color DisabledCheckBoxLine { get; init; }

    /// <summary>Fill of a checked box under the pointer or pressed. Any other checked box has <see cref="Accent"/>.</summary>
    internal Color HoveredChecked => Mix(Accent, Color.White, 1 / 12f);

    /// <summary>Fill of a checked box that is disabled.</summary>
    public required Color DisabledChecked { get; init; }

    /// <summary>Mark in a checked box.</summary>
    internal static Color CheckMark => Color.Black;

    /// <summary>Mark in a checked box that is disabled.</summary>
    public required Color DisabledCheckMark { get; init; }

    /// <summary>Tick mark below a slider.</summary>
    internal static Color TickMark => Color.FromArgb(196, 196, 196);

    /// <summary>Text in an empty field.</summary>
    public required Color Placeholder { get; init; }

    /// <summary>Background of the bytes and characters in a hex view, beside the offsets.</summary>
    public required Color HexBytes { get; init; }

    /// <summary>Darker or lighter squares behind transparent parts of a texture. The others are gray in both themes.</summary>
    public required Color Checkerboard { get; init; }

    /// <summary>Line numbers of a text viewer.</summary>
    public required Color LineNumber { get; init; }

    /// <summary>Background of the selection in a text viewer.</summary>
    public required Color SelectionFill { get; init; }

    /// <summary>Text on <see cref="SelectionFill"/>.</summary>
    internal static Color SelectedText => Color.White;

    /// <summary>Caret of a text viewer.</summary>
    public required Color Caret { get; init; }

    /// <summary>Line of the caret in a text viewer, over the background.</summary>
    internal Color CurrentLine => Color.FromArgb(50, SelectionFill);

    /// <summary>First kind of brackets of a language that belong to the caret in a text viewer, over the background.</summary>
    internal static Color FirstBrackets => Color.FromArgb(80, 0, 255, 0);

    /// <summary>Second kind of brackets of a language that belong to the caret in a text viewer, over the background.</summary>
    internal static Color SecondBrackets => Color.FromArgb(60, 255, 0, 0);

    /// <summary>Colors and fonts of the text in a text viewer.</summary>
    public required SyntaxColors Syntax { get; init; }

    /// <summary>Circle behind a close button under the pointer, on the selected tab or a dialog.</summary>
    public required Color SelectedTabCloseButton { get; init; }

    /// <summary>Circle behind a close button under the pointer, on any other tab.</summary>
    public required Color HoveredTabCloseButton { get; init; }

    /// <summary>Ring behind the moving part of a spinner.</summary>
    internal Color SpinnerRing => Color.FromArgb(40, Contrast);

    /// <summary>Part of a scrollbar that can be dragged.</summary>
    public required Color ScrollThumb { get; init; }

    /// <summary><see cref="ScrollThumb"/> under the pointer.</summary>
    internal Color HoveredScrollThumb => Mix(ScrollThumb, Contrast, 0.25f);

    /// <summary><see cref="ScrollThumb"/> while dragged.</summary>
    internal Color HeldScrollThumb => Mix(ScrollThumb, Contrast, 0.5f);

    /// <summary>Line between the columns of a list, which only the dark theme shows.</summary>
    public required Color ColumnLine { get; init; }

    /// <summary>Selected row of a list with the focus, and a flat button that is on, over the background.</summary>
    internal Color SelectedRow => Color.FromArgb(64, Accent);

    /// <summary>Selected row of a list without the focus, over the background of the list.</summary>
    internal Color UnfocusedRow => Color.FromArgb(32, Contrast);

    /// <summary>Row or flat button under the pointer, over the background.</summary>
    internal Color HoveredRow => Color.FromArgb(32, Accent);

    /// <summary>Arrow of a closed tree row or a folded group.</summary>
    public required Color ClosedTreeArrow { get; init; }

    /// <summary>Arrow of an open tree row or group, or of a closed tree row under the pointer.</summary>
    public required Color OpenTreeArrow { get; init; }

    /// <summary>Arrow of an open tree row under the pointer.</summary>
    public required Color HoveredOpenTreeArrow { get; init; }

    /// <summary>Background of a tooltip.</summary>
    public required Color Tooltip { get; init; }

    /// <summary>Line around a tooltip.</summary>
    public required Color TooltipLine { get; init; }

    public required Color TooltipText { get; init; }

    /// <summary>Background of the title of a dialog.</summary>
    public required Color DialogTitle { get; init; }

    /// <summary>Colors that only graphs have.</summary>
    public required GraphColors Graph { get; init; }

    /// <summary>Zero line of the played part of a waveform, and tips of the bars in the rest.</summary>
    internal static Color WaveformMiddle => Color.FromArgb(0, 75, 189);

    /// <summary>Zero line of the part of a waveform that is still to come.</summary>
    internal static Color WaveformRest => Color.FromArgb(0, 40, 102);

    /// <summary>Soft shadow around a popup or dialog.</summary>
    internal static Color Shadow => Color.FromArgb(96, Color.Black);

    /// <summary>Distance that the shadow reaches beyond a popup or dialog, in pixels at 100% scale.</summary>
    internal const int ShadowWidth = 12;

    /// <summary>Distance that the shadow is moved down, in pixels at 100% scale.</summary>
    internal const int ShadowOffset = 4;

    /// <summary>Corner radius of menus, dialogs, tabs and the content below them, in pixels at 100% scale.</summary>
    internal const int LargeRadius = 8;

    /// <summary>Space around and between the controls of a page and the parts of a menu, in pixels at 100% scale.</summary>
    internal const int Spacing = 8;

    /// <summary>Space below a group, between the parts of a page and inside a code box, in pixels at 100% scale.</summary>
    internal const int LargeSpacing = 16;

    /// <summary>Padding of popups, and space around title bar buttons and small parts, in pixels at 100% scale.</summary>
    internal const int SmallSpacing = 4;

    /// <summary>Thin space in tab bars, list rows and the bottom panel, in pixels at 100% scale.</summary>
    internal const int ThinSpacing = 2;

    /// <summary>Width and height of the icons in menus, tabs and rows, in pixels at 100% scale.</summary>
    internal const int IconSize = 24;

    /// <summary>Longest side of the arrow of a tree row, group or dropdown, in pixels at 100% scale.</summary>
    internal const int ArrowSize = 8;

    /// <summary>Width and height of the logo and the icons in the menu bar, in pixels at 100% scale. The files have free space around the picture.</summary>
    internal const int TitleBarIconSize = 20;

    /// <summary>Width of a scrollbar, in pixels at 100% scale.</summary>
    internal const int ScrollbarWidth = 17;

    /// <summary>Width of the column with the boxes of blocks that fold, in pixels at 100% scale.</summary>
    internal const int FoldColumnWidth = 15;

    /// <summary>Space below and right of the pointer position that the arrow covers, in pixels at 100% scale.</summary>
    internal const int PointerSize = 20;

    /// <summary>Width at which a text beside the pointer wraps or is cut, in pixels at 100% scale.</summary>
    internal const int LargestHintWidth = 400;

    /// <summary>Corner radius of buttons and fields, in pixels at 100% scale.</summary>
    internal const int FrameRadius = 5;

    /// <summary>Corner radius of the highlighted row of a menu or dropdown list, in pixels at 100% scale. Fits inside of <see cref="LargeRadius"/>.</summary>
    internal const int RowRadius = LargeRadius - SmallSpacing;

    /// <summary>Width of the focus outline, in pixels at 100% scale.</summary>
    internal const int FocusOutlineWidth = 3;

    /// <summary>Space between the edge and the content of buttons and fields, in pixels at 100% scale.</summary>
    internal static readonly Edges FramePadding = new(Left: Spacing, Top: 5, Right: Spacing, Bottom: 5);

    /// <summary>Space between the edge and the icon of a flat button, in pixels at 100% scale.</summary>
    internal static readonly Edges FlatPadding = new(5);

    /// <summary>Width of a field or slider in em, before growing into free space.</summary>
    internal const int FieldWidth = 8;

    /// <summary>Width of the line that marks the picked color, in pixels at 100% scale.</summary>
    internal const int ColorMarkWidth = 2;

    /// <summary>Inverts each channel of an opaque color.</summary>
    internal static Color Invert(Color color) => Color.FromArgb(255 - color.R, 255 - color.G, 255 - color.B);

    /// <summary>Gets the body of a tinted node in a graph.</summary>
    public Color GetGraphBodyTint(GraphHueColors hue) => Mix(AppSoft, hue.Category, 0.55f);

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
        TextSize.Large => 12,
        TextSize.Heading => 16,
        _ => 10,
    };
}
