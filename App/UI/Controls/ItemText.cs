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

    /// <summary>Whether the text stands out less. Set by the control around the text, which is drawn first.</summary>
    public bool IsSoft { get; set; }

    /// <summary>Index of the character with a line below, or null.</summary>
    public int? UnderlinedIndex { get; set; }

    /// <summary>Adds a text to the current control.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="text">Text to show. Not listed for automation, which knows the control around the text.</param>
    /// <param name="size">Font size.</param>
    /// <param name="style">Layout options of the text.</param>
    public static ItemText Add(Ui ui, string text, TextSize size, in LayoutStyle style = default, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var item = ui.Add<ItemText>(Role.Label, string.Empty, file, line, style);
        item.Text = ui.Fonts.Shape(text);
        item.Dots = ui.Fonts.Shape("...");
        item.FontSize = ui.Scale.ToFontPixels(Theme.GetFontSize(size));
        return item;
    }

    /// <summary>Measures the text, which can shrink to the first letter in front of "...".</summary>
    public override Measurement Measure(int width)
    {
        var whole = Text!.Measure(FontSize, int.MaxValue);
        var firstLetter = (int)MathF.Ceiling(Text.GetPosition(1) * FontSize);
        var cutWidth = firstLetter + Dots!.Measure(FontSize, int.MaxValue).Width;

        return whole with { SmallestWidth = Math.Min(whole.Width, cutWidth) };
    }

    /// <summary>Gives the tooltip to the control around the text.</summary>
    public override void OnTextCut() => ((Control)Parent!).OnTextCut();

    public override void Draw(Painter painter)
    {
        var color = IsSoft ? Theme.Current.ContrastSoft : Theme.Current.Contrast;
        painter.Text(Place, Text!, FontSize, color);

        if (UnderlinedIndex is { } index)
        {
            painter.ClipTo(Place);
            painter.Underline(Place.Location, Text!, FontSize, index, color);
        }
    }
}
