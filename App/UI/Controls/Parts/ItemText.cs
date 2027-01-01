using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;
using ValveResourceFormat.UI.Text;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Text inside of another control, such as a menu item or a tab. Stays on one line, cut with "..." when the space is too small, unless it <see cref="Wraps"/>.</summary>
internal sealed class ItemText : Control
{
    private ShapedText? Text;
    private ShapedText? Dots;

    /// <summary>Font size in pixels per em.</summary>
    public int FontSize { get; set; }

    /// <summary>Whether the text stands out less, as that of a disabled control does. Set by the control around the text, which is drawn first.</summary>
    public bool IsSoft { get; set; }

    /// <summary>Whether the text is on <see cref="Theme.Attention"/>. Set in the same way as <see cref="IsSoft"/>.</summary>
    public bool IsOnAttention { get; set; }

    /// <summary>Index of the character with a line below, or null.</summary>
    public int? UnderlinedIndex { get; set; }

    /// <summary>Width in em that the layout uses instead of the width of the text, or null. The text can then shrink to nothing, unless it <see cref="IsNeverCut"/>.</summary>
    public int? FixedWidth { get; set; }

    /// <summary>Whether the text keeps the whole width in a row that is too narrow.</summary>
    public bool IsNeverCut { get; set; }

    /// <summary>Whether the text stays whole in a narrow row until the words beside break, as that of a button.</summary>
    public bool IsCutLast { get; set; }

    /// <summary>Whether the text can shrink to nothing, and not only to one letter with "...".</summary>
    public bool CanVanish { get; set; }

    /// <summary>Whether the text goes on in another line and is not cut.</summary>
    public bool Wraps { get; set; }

    /// <summary>Place of the "..." when the text is too wide.</summary>
    public TextCut Cut { get; set; }

    /// <summary>Whether a text is or has a path.</summary>
    public static bool IsPath(string text) => text.AsSpan().ContainsAny('/', '\\');

    /// <summary>Gets the cut that keeps both ends of a path, and the start of any other text.</summary>
    public static TextCut GetCut(string text) => IsPath(text) ? TextCut.Middle : TextCut.End;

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
        if (Wraps)
        {
            return Text!.Measure(FontSize, width);
        }

        var measured = Text!.MeasureCut(FontSize, Dots!);

        // A limited width comes after the layout, where the width of the text tells whether it is cut
        if (width == int.MaxValue && FixedWidth is { } fixedWidth)
        {
            var shownWidth = fixedWidth * FontSize;
            return new Measurement(shownWidth, measured.Height, smallestWidth: IsNeverCut ? shownWidth : 0);
        }

        if (IsNeverCut)
        {
            return new Measurement(measured.Width, measured.Height, measured.Width);
        }

        if (CanVanish)
        {
            measured = measured with { SmallestWidth = 0, UnbrokenWidth = 0 };
        }

        return IsCutLast ? measured with { UnbrokenWidth = measured.Width } : measured;
    }

    /// <summary>Gives the tooltip to the control around the text.</summary>
    public override void OnTextCut() => ((Control)Parent!).OnTextCut();

    public override void Draw(Painter painter)
    {
        var color = IsSoft || !IsEnabled ? Theme.Current.ContrastSoft : Theme.Current.Contrast;

        if (IsOnAttention)
        {
            color = Theme.AttentionText;
        }

        if (Wraps)
        {
            painter.Text(Place, Text!, FontSize, color, wraps: true);
            return;
        }

        painter.CutText(Place, Text!, FontSize, color, Cut);

        if (UnderlinedIndex is { } index)
        {
            painter.ClipTo(Place);
            painter.Underline(Place.Location, Text!, FontSize, index, color);
        }
    }
}
