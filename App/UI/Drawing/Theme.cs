using System.Drawing;
using System.Threading;

namespace Source2Viewer.UI.Drawing;

/// <summary>Colors and sizes of the UI. The two themes differ only in the colors.</summary>
public sealed class Theme
{
    public static Theme Dark { get; } = new()
    {
        App = Color.FromArgb(22, 25, 32),
        AppMiddle = Color.FromArgb(34, 39, 51),

        Contrast = Color.White,

        ControlBoxHighlight = Color.FromArgb(67, 67, 67),
        ControlBoxHighlightCloseButton = Color.FromArgb(240, 20, 20),

        Accent = Color.FromArgb(99, 161, 255),
    };

    public static Theme Light { get; } = new()
    {
        App = Color.FromArgb(218, 218, 218),
        AppMiddle = Color.FromArgb(236, 236, 236),

        Contrast = Color.Black,

        ControlBoxHighlight = Color.FromArgb(170, 170, 170),
        ControlBoxHighlightCloseButton = Color.FromArgb(240, 20, 20),

        Accent = Color.FromArgb(99, 161, 255),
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

    /// <summary>For any element which needs contrast from the background, like text</summary>
    public required Color Contrast { get; init; }

    /// <summary>For hover state of buttons in the control box except close, (_ [] buttons)</summary>
    public required Color ControlBoxHighlight { get; init; }

    /// <summary>For hover state of close button in the control box, (X button)</summary>
    public required Color ControlBoxHighlightCloseButton { get; init; }

    /// <summary>For anything that needs to be accented</summary>
    public required Color Accent { get; init; }

    /// <summary>Space around and between the controls of a page, in pixels at 100% scale.</summary>
    internal const int Spacing = 8;

    /// <summary>Gets the font size in points.</summary>
    internal static float GetFontSize(TextSize size) => size switch
    {
        TextSize.Small => 9,
        _ => 10,
    };
}
