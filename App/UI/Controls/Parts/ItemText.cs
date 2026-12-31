using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;
using ValveResourceFormat.UI.Text;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Text on one line inside of another control, such as a menu item or a tab. Cut with "..." when the space is too small.</summary>
internal sealed class ItemText : Control
{
    private ShapedText? Text;
    private ShapedText? Dots;

    /// <summary>Font size in pixels per em.</summary>
    public int FontSize { get; set; }

    /// <summary>Whether the text stands out less, as that of a disabled control does. Set by the control around the text, which is drawn first.</summary>
    public bool IsSoft { get; set; }

    /// <summary>Index of the character with a line below, or null.</summary>
    public int? UnderlinedIndex { get; set; }

    /// <summary>Width in em that the layout uses instead of the width of the text, or null. The text can then shrink to nothing.</summary>
    public int? FixedWidth { get; set; }

    /// <summary>Whether the text keeps the whole width in a row that is too narrow.</summary>
    public bool IsNeverCut { get; set; }

    /// <summary>Whether a text that is too wide keeps both ends, as a path does.</summary>
    public bool CutsMiddle { get; set; }

    /// <summary>Whether a text is or has a path, for <see cref="CutsMiddle"/>.</summary>
    public static bool IsPath(string text) => text.AsSpan().ContainsAny('/', '\\');

    /// <summary>Adds a text to the current control.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="text">Text to show. Not listed for automation, which knows the control around the text.</param>
    /// <param name="size">Font size.</param>
    /// <param name="style">Layout options of the text.</param>
    /// <param name="font">Font of the text.</param>
    public static ItemText Add(Ui ui, string text, TextSize size, in LayoutStyle style = default, TextFont font = TextFont.Regular, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var item = ui.Add<ItemText>(Role.Label, string.Empty, file, line, style);
        item.Text = ui.Fonts.Shape(text.ReplaceLineEndings(" "), font);
        item.Dots = ui.Fonts.ShapeDots(item.Text.Font);
        item.FontSize = ui.Scale.ToFontPixels(size);
        return item;
    }

    public override Measurement Measure(int width)
    {
        var measured = Text!.MeasureCut(FontSize, Dots!);

        // A limited width comes after the layout, where the width of the text tells whether it is cut
        if (width == int.MaxValue && FixedWidth is { } fixedWidth)
        {
            return new Measurement(fixedWidth * FontSize, measured.Height);
        }

        if (IsNeverCut)
        {
            return new Measurement(measured.Width, measured.Height, measured.Width);
        }

        return measured;
    }

    /// <summary>Gives the tooltip to the control around the text.</summary>
    public override void OnTextCut() => ((Control)Parent!).OnTextCut();

    public override void Draw(Painter painter)
    {
        var color = IsSoft || !IsEnabled ? Theme.Current.ContrastSoft : Theme.Current.Contrast;

        if (CutsMiddle)
        {
            painter.MiddleCutText(Place, Text!, FontSize, color);
        }
        else
        {
            painter.Text(Place, Text!, FontSize, color);
        }

        if (UnderlinedIndex is { } index)
        {
            painter.ClipTo(Place);
            painter.Underline(Place.Location, Text!, FontSize, index, color);
        }
    }
}
