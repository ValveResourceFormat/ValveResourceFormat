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

    private ShapedText? Title;

    /// <summary>Font size in pixels per em.</summary>
    private int FontSize;

    private int LineHeight;
    private int RowHeight;

    /// <summary>Width and height of the mark in pixels.</summary>
    private int IconSize;

    /// <summary>Space at both sides, and between title and mark, in pixels.</summary>
    private int Space;

    /// <summary>Object of the column, which the table identifies it by.</summary>
    public object Column { get; private set; } = null!;

    /// <summary>Width of the column in pixels, before growing into free space.</summary>
    public int FullWidth { get; private set; }

    /// <summary>Width in pixels that shows the whole title and the mark. The mark has a place in every header, so that sorting changes no width.</summary>
    public int TitleWidth { get; private set; }

    /// <summary>Smallest width in pixels that the user can set, which leaves the mark in view.</summary>
    public int SmallestWidth => IconSize + 2 * Space;

    /// <summary>Whether the rows are sorted downwards by the column, or null when another column sorts them.</summary>
    public bool? IsDescending { get; set; }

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
        => Header.Cells[0] == this ? Place : Rectangle.FromLTRB(Place.Left + Space, Place.Top, Place.Right, Place.Bottom);

    private static Icon OpenIcon(string name) => new(() => typeof(TableHeaderCell).Assembly.GetManifestResourceStream(name)!);

    /// <summary>Gets the layout of a column.</summary>
    /// <param name="grows">Whether the column takes a share of the free width.</param>
    public static LayoutStyle GetStyle(bool grows) => new()
    {
        Width = new Sizing(grows),
        Padding = new Edges(Theme.SmallSpacing, 0, Theme.SmallSpacing, 0),
    };

    /// <summary>Takes the column and measures its width. Call in each build.</summary>
    /// <param name="ui">Builder of the window.</param>
    /// <param name="column">Object of the column.</param>
    /// <param name="width">Width from the user in pixels at 100% scale, or null for none.</param>
    /// <param name="usualText">Text that fits into the column, or null for a column that grows.</param>
    public void Update(Ui ui, object column, float? width, string? usualText)
    {
        Column = column;
        Title = ui.Fonts.Shape(Name);
        FontSize = ui.Scale.ToFontPixels(TextSize.Normal);
        LineHeight = ui.Fonts.GetLineHeight(FontSize);
        RowHeight = ListControl.GetRowHeight(ui);
        IconSize = ui.Scale.ToPixels(Theme.IconSize);
        Space = ui.Scale.ToPixels(Theme.SmallSpacing);
        TitleWidth = Title.Measure(FontSize, int.MaxValue).Width + IconSize + 3 * Space;

        if (width != null)
        {
            FullWidth = ui.Scale.ToPixels(width.Value);
        }
        else if (usualText == null)
        {
            FullWidth = Theme.FieldWidth * FontSize;
        }
        else
        {
            var usualWidth = ui.Fonts.Shape(usualText).Measure(FontSize, int.MaxValue).Width + 2 * Space;
            FullWidth = Math.Max(TitleWidth, usualWidth);
        }
    }

    /// <summary>Measures a column that never shrinks, because the table scrolls sideways instead.</summary>
    public override Measurement Measure(int width)
    {
        var contentWidth = FullWidth - 2 * Space;
        return new Measurement(contentWidth, RowHeight, contentWidth);
    }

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
        var right = ContentPlace.Right;

        if (IsDescending is { } isDescending)
        {
            var mark = isDescending ? DescendingMark : AscendingMark;
            var top = Place.Y + (Place.Height - IconSize) / 2;
            painter.Icon(new Rectangle(right - IconSize, top, IconSize, IconSize), mark, isUrgent: true);
            right -= Space + IconSize;
        }

        var titlePlace = Rectangle.FromLTRB(ContentPlace.X, Place.Y + (Place.Height - LineHeight) / 2, right, Place.Bottom);
        painter.Text(titlePlace, Title!, FontSize, theme.Contrast);
        painter.Box(Rectangle.FromLTRB(Place.Right - painter.LineWidth, Place.Top, Place.Right, Place.Bottom), theme.Border);

        if (Header.Look.HasFocusRing && Header.FocusedPart == this)
        {
            painter.Border(Place, theme.FocusedFrameLine);
        }
    }
}
