using System.Drawing;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;
using ValveResourceFormat.UI.Text;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Title of a column, with a mark while the rows are sorted by the column. The cells below have the same left and right edge.</summary>
internal sealed class TableHeaderCell : PressableControl
{
    private static readonly Icon AscendingMark = OpenIcon("SortUp.svg");
    private static readonly Icon DescendingMark = OpenIcon("SortDown.svg");

    /// <summary>Space at both sides of the title and of the cells below, in pixels at 100% scale.</summary>
    public const int Spacing = Theme.Spacing;

    /// <summary>Width of a column of buttons in pixels at 100% scale, unless the text of the buttons needs more.</summary>
    private const int ButtonWidth = 56;

    /// <summary>Width of a growing column in a table for reading without free space, in font sizes. Small, so that many columns fit beside each other.</summary>
    private const int ReadingWidth = 5;

    private ShapedText? Title;

    /// <summary>Width of <see cref="Title"/> in pixels.</summary>
    private int TextWidth;

    /// <summary>Font size in pixels per em.</summary>
    private int FontSize;

    private int LineHeight;
    private int Height;

    /// <summary>Width and height of the mark in pixels.</summary>
    private int IconSize;

    /// <summary>Space at both sides in pixels.</summary>
    private int Space;

    /// <summary>Space between title and mark in pixels.</summary>
    private int MarkSpace;

    /// <summary>Object of the column, which the table identifies it by.</summary>
    public object Column { get; private set; } = null!;

    /// <summary>Width of the column in pixels, before growing into free space.</summary>
    public int FullWidth { get; private set; }

    /// <summary>Width in pixels that shows the whole title and the mark. The mark has a place in every header, except in a table for reading, so that sorting changes no width.</summary>
    public int TitleWidth { get; private set; }

    /// <summary>Smallest width in pixels that the user can set, which leaves the mark in view in a table for reading. Any other column can go away.</summary>
    public int SmallestWidth { get; private set; }

    /// <summary>Whether the rows are sorted downwards by the column, or null when another column sorts them.</summary>
    public bool? IsDescending { get; set; }

    /// <summary>Width in pixels without a change by the user, before growing into free space.</summary>
    public int UsualWidth { get; private set; }

    /// <summary>Whether the column takes free width now.</summary>
    public bool Grows { get; set; }

    /// <summary>Whether the cells below cut a text that is too wide in the middle.</summary>
    public bool CutsMiddle { get; set; }

    /// <summary>Value of <see cref="TableColumn{T}.IsLink"/>.</summary>
    public bool IsLink { get; set; }

    /// <summary>Whether the cells below are buttons. The header then shows no title, and nothing can press it. Set before <see cref="Update"/>.</summary>
    public bool IsButton { get; set; }

    public override bool IsInteractive => !IsButton;

    public TableHeader Header => (TableHeader)Parent!.Parent!;

    public override string? Value => IsDescending switch
    {
        true => "descending",
        false => "ascending",
        null => null,
    };

    public override bool TakesFocus => false;

    /// <summary>Place without the part at the left that belongs to the <see cref="TableColumnEdge"/> of the column before.</summary>
    public override Rectangle PointerPlace
        => Header.Cells[0] == this ? Place : Rectangle.FromLTRB(Place.Left + Scale.ToPixels(TableColumnEdge.Reach), Place.Top, Place.Right, Place.Bottom);

    private static Icon OpenIcon(string name) => new(() => typeof(TableHeaderCell).Assembly.GetManifestResourceStream(name)!);

    /// <summary>Gets the layout of a column.</summary>
    /// <param name="grows">Whether the column takes a share of the free width.</param>
    public static LayoutStyle GetStyle(bool grows) => new()
    {
        Width = new Sizing(grows),
    };

    /// <summary>Takes the column and measures its width. Call in each build.</summary>
    /// <param name="ui">Builder of the window.</param>
    /// <param name="column">Object of the column.</param>
    /// <param name="width">Width from the user in pixels at 100% scale, or null for none.</param>
    /// <param name="usualText">Text that fits into the column, or null for a column that grows.</param>
    /// <param name="cellFont">Font of the cells below.</param>
    /// <param name="isForReading">Whether the table is for reading.</param>
    public void Update(Ui ui, object column, float? width, string? usualText, TextFont cellFont, bool isForReading)
    {
        Column = column;
        Title = ui.Fonts.Shape(Name);
        FontSize = ui.Scale.ToFontPixels(TextSize.Normal);
        LineHeight = ui.Fonts.GetLineHeight(FontSize);
        Height = ListControl.GetRowHeight(ui) + ui.Scale.ToPixels(Theme.Spacing);
        IconSize = ui.Scale.ToPixels(Theme.IconSize);
        Space = ui.Scale.ToPixels(Spacing);
        MarkSpace = ui.Scale.ToPixels(Theme.SmallSpacing);
        TextWidth = Title.Measure(FontSize, int.MaxValue).Width;
        TitleWidth = IsButton ? ui.Scale.ToPixels(ButtonWidth) : TextWidth + MarkSpace + IconSize + 2 * Space;
        SmallestWidth = isForReading ? IconSize + 2 * Space : 0;

        if (usualText == null)
        {
            var growingWidth = isForReading ? ReadingWidth : Theme.FieldWidth;
            UsualWidth = growingWidth * FontSize;
        }
        else
        {
            var usualTextWidth = ui.Fonts.Shape(usualText, cellFont).Measure(FontSize, int.MaxValue).Width;

            // In a table for reading, the mark cuts the title instead of taking width from the other columns
            var usualTitleWidth = isForReading && !IsButton ? TextWidth + 2 * Space : TitleWidth;
            UsualWidth = Math.Max(usualTitleWidth, usualTextWidth + 2 * Space);
        }

        FullWidth = width == null ? UsualWidth : Math.Max(ui.Scale.ToPixels(width.Value), SmallestWidth);
    }

    /// <summary>Measures a column that never shrinks, because the table scrolls sideways instead.</summary>
    public override Measurement Measure(int width) => new(FullWidth, Height, FullWidth);

    public override bool Press(Ui ui, bool isByKey) => !IsButton && base.Press(ui, isByKey);

    /// <summary>Gives the focus to the rows after a click.</summary>
    public override void OnClick(Ui ui, in InputEvent input)
    {
        base.OnClick(ui, input);
        Page!.LastFocused = Header.List;
        Page.FocusLast();
    }

    public override void Draw(Painter painter)
    {
        var theme = Theme.Current;
        var textLeft = Place.Left + Space;
        var right = Place.Right - Space;
        painter.ClipTo(Place);

        if (IsDescending is { } isDescending)
        {
            var mark = isDescending ? DescendingMark : AscendingMark;
            var left = Math.Min(textLeft + TextWidth + MarkSpace, right - IconSize);
            var top = Place.Y + (Place.Height - IconSize) / 2;
            painter.Icon(new Rectangle(left, top, IconSize, IconSize), mark, isUrgent: true, isDisabled: !IsEnabled);
            right = left - MarkSpace;
        }

        if (!IsButton)
        {
            var titlePlace = Rectangle.FromLTRB(textLeft, Place.Y + (Place.Height - LineHeight) / 2, right, Place.Bottom);
            var titleColor = IsEnabled ? theme.Contrast : theme.ContrastSoft;
            painter.Text(titlePlace, Title!, FontSize, titleColor);
        }

        if (Header.HasLineAfter(this))
        {
            var space = Header.IsForReading ? 0 : Space;
            painter.Box(Rectangle.FromLTRB(Place.Right - painter.LineWidth, Place.Top + space, Place.Right, Place.Bottom - space), theme.Border);
        }

        if (Header.Look.HasFocusRing && Header.FocusedPart == this)
        {
            painter.Border(Place, theme.FocusedFrameLine);
        }
    }
}
