using System.Drawing;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.UI.Controls;

/// <summary>
/// Row with the titles of the columns, which has the focus for all of them. Left and Right go along the titles, and Enter sorts.
/// Keeps the widths from the user, and scrolls sideways together with the rows while the columns don't fit.
/// </summary>
internal sealed class TableHeader : Control
{
    /// <summary>Layout of the row, as wide as the rows below beside their scrollbar.</summary>
    public static readonly LayoutStyle Style = new()
    {
        Arrangement = Arrangement.Row,
        Width = Sizing.Grow,
        Height = new Sizing(Grows: false, FitsContent: true),
        Padding = new Edges(0, 0, Theme.ScrollbarWidth, 0),
        SlidesX = true,
    };

    /// <summary>Widths by <see cref="TableHeaderCell.Column"/> since the user has changed one. Never changed, only replaced.</summary>
    public Dictionary<object, TableColumnWidth> Widths { get; set; } = [];

    /// <summary>Titles of the current build, from left to right.</summary>
    public List<TableHeaderCell> Cells { get; } = [];

    /// <summary>Rows below the header.</summary>
    public ListControl? List { get; set; }

    /// <summary>Whether the cells below are for reading. The header then has a lighter background, and full lines around the titles.</summary>
    public bool IsForReading { get; set; }

    /// <summary>Sideways position of header and rows, in pixels at 100% scale. The list below shows and drags the bar.</summary>
    public Scrollbar Scrollbar { get; } = new(isHorizontal: true, stopsAtUnits: false);

    /// <summary>Distance in pixels that the last layout moved the columns to the left.</summary>
    private int ShownOffset => (int)Math.Round(Scrollbar.ShownOffset * Scale.Factor);

    /// <summary>Width of all columns in pixels.</summary>
    private int ColumnsWidth;

    /// <summary>Right edge of the last column in pixels of the window.</summary>
    public int ColumnsRight => ContentPlace.Left - ShownOffset + ColumnsWidth;

    /// <summary>Whether the columns leave no free space at the right.</summary>
    public bool IsFilled => ColumnsRight >= ContentPlace.Right;

    /// <summary>Width in pixels by which the columns are wider than the header, or negative for the free space.</summary>
    public int HiddenWidth => ColumnsWidth - ContentPlace.Width;

    /// <summary>Smallest width in pixels at which the header doesn't scroll, without the columns that hide.</summary>
    public int SmallestWidth { get; private set; }

    /// <summary>Whether the mouse holds a <see cref="TableColumnEdge"/>.</summary>
    private bool HasHeldEdge;

    /// <summary>Index of the title that Enter presses, unless a narrow table hides that column.</summary>
    private int FocusedColumn;

    /// <summary>Index of the title that Enter pressed, or null. Set only for the build that returns the result.</summary>
    public int? ChosenColumn { get; private set; }

    /// <summary>Whether the header takes the wheel for the rows.</summary>
    public override bool IsInteractive => true;

    public override bool TakesButton(MouseButton button) => false;

    public override bool TakesWheel => List!.TakesWheel;

    public override Control FocusedPart => Cells[GetFocusedColumn()];

    /// <summary>Forgets the columns of the last build. Call before the first <see cref="Add"/>.</summary>
    public void Begin()
    {
        Cells.Clear();
        SmallestWidth = Scale.ToPixels(Theme.ScrollbarWidth);
        HasHeldEdge = false;
    }

    /// <summary>Gets the turn in which a column is hidden. The ones with a width in <see cref="Widths"/> stay, or a wider column would hide them.</summary>
    public int GetHideOrder(object column, int hideOrder) => Widths.ContainsKey(column) ? 0 : hideOrder;

    /// <summary>Adds the next column of the build, after both controls were updated. A column of buttons has no edge to drag.</summary>
    public void Add(TableHeaderCell cell, TableColumnEdge? edge, int hideOrder)
    {
        Cells.Add(cell);
        HasHeldEdge |= edge is { IsHeld: true };

        if (hideOrder == 0)
        {
            SmallestWidth += cell.FullWidth;
        }
    }

    /// <summary>Gets the width of a column from <see cref="Widths"/>, or null for none.</summary>
    public TableColumnWidth? GetWidth(object column) => Widths.TryGetValue(column, out var width) ? width : null;

    /// <summary>Whether another shown column than these two takes free width.</summary>
    public bool HasGrowingBeside(TableHeaderCell cell, TableHeaderCell? next)
        => Cells.Exists(other => other.Grows && !other.IsHidden && other != cell && other != next);

    /// <summary>Finds the next column at the right that is not hidden, or null after the last one. Its width can be 0.</summary>
    public TableHeaderCell? FindNext(TableHeaderCell cell)
    {
        var column = Cells.FindIndex(Cells.IndexOf(cell) + 1, static next => !next.IsHidden);
        return column < 0 ? null : Cells[column];
    }

    /// <summary>Finds the next column, whose width changes together with this one. Null for none and for a column of buttons.</summary>
    public TableHeaderCell? FindNextToResize(TableHeaderCell cell) => FindNext(cell) is { IsButton: false } next ? next : null;

    /// <summary>Whether the right edge of a column can move. Not that of the last one to resize while the columns fill the header exactly.</summary>
    public bool CanResize(TableHeaderCell cell) => HiddenWidth != 0 || FindNextToResize(cell) != null;

    /// <summary>Whether a line separates the column from the space at the right. Not at the edge of the header.</summary>
    public bool HasLineAfter(TableHeaderCell cell) => HiddenWidth != 0 || FindNext(cell) != null;

    /// <summary>Gets new <see cref="Widths"/> that keep all shown columns as wide as they are. The growing ones go on to share the free width.</summary>
    public Dictionary<object, TableColumnWidth> KeepWidths()
    {
        var widths = new Dictionary<object, TableColumnWidth>(Widths);

        foreach (var other in Cells)
        {
            if (other.IsHidden)
            {
                continue;
            }

            var width = other.Place.Width;

            if (other.Grows)
            {
                width = Math.Min(width, other.UsualWidth);
            }

            widths[other.Column] = new TableColumnWidth(width / Scale.Factor, other.Grows);
        }

        return widths;
    }

    /// <summary>Makes a column as wide as the title and the longest text of the visible rows need. The growing ones go on to share the free width.</summary>
    public void FitWidth(Ui ui, TableHeaderCell cell)
    {
        var pixels = Math.Max(cell.TitleWidth, List!.MeasureColumn(ui, Cells.IndexOf(cell)));
        var widths = KeepWidths();
        widths[cell.Column] = new TableColumnWidth(pixels / Scale.Factor, Grows: false);

        foreach (var other in Cells)
        {
            if (other.Grows && !other.IsHidden && other != cell)
            {
                // Bring back a column that a drag has made narrow
                widths[other.Column] = new TableColumnWidth(other.UsualWidth / Scale.Factor, Grows: true);
            }
        }

        Widths = widths;
    }

    public override int Slide(int contentWidth)
    {
        ColumnsWidth = contentWidth - (Place.Width - ContentPlace.Width);
        SetScrollbarPlace(Scrollbar.Place);
        Scrollbar.Show();
        return ShownOffset;
    }

    /// <summary>Sets the place of the scrollbar in pixels of the window. Call after the layout of the rows.</summary>
    public void SetScrollbarPlace(Rectangle place)
    {
        var factor = Scale.Factor;
        var scrolledWidth = ColumnsWidth;

        if (HasHeldEdge)
        {
            // Don't scroll back while a column gets narrower, or the edge would leave the pointer
            scrolledWidth = Math.Max(scrolledWidth, ShownOffset + ContentPlace.Width);
        }

        Scrollbar.SetSizes(scrolledWidth / factor, ContentPlace.Width / factor, factor, place);
    }

    public override bool OnInput(Ui ui, in InputEvent input)
    {
        if (input.Kind == InputKind.FocusGained)
        {
            ShowFocusedColumn(ui);
            return false;
        }

        if (input.Kind == InputKind.WheelTurned)
        {
            return List!.OnInput(ui, input);
        }

        if (input is not { Kind: InputKind.KeyPressed, Modifiers: KeyModifiers.None })
        {
            return false;
        }

        var column = GetFocusedColumn();

        switch (input.Key)
        {
            case Key.Left:
                FocusColumn(ui, FindShownColumn(column - 1, step: -1, skipsButtons: true));
                return true;

            case Key.Right:
                FocusColumn(ui, FindShownColumn(column + 1, step: 1, skipsButtons: true));
                return true;

            case Key.Home:
                FocusColumn(ui, FindShownColumn(0, step: 1, skipsButtons: true));
                return true;

            case Key.End:
                FocusColumn(ui, FindShownColumn(Cells.Count - 1, step: -1, skipsButtons: true));
                return true;

            case Key.Enter:
                if (!input.IsRepeat)
                {
                    ChosenColumn = column;
                }

                return true;

            default:
                return false;
        }
    }

    /// <summary>Gets <see cref="FocusedColumn"/>, or the closest column that shows.</summary>
    private int GetFocusedColumn() => GetShownColumn(FocusedColumn);

    /// <summary>Gets the index of a column, or of the closest one that shows, to the left first. 0 before the first layout.</summary>
    public int GetShownColumn(int column)
    {
        var shown = FindShownColumn(Math.Min(column, Cells.Count - 1), step: -1);

        if (shown < 0)
        {
            shown = FindShownColumn(0, step: 1);
        }

        return Math.Max(shown, 0);
    }

    /// <summary>Finds the first column that is not hidden and has a width, or returns -1.</summary>
    /// <param name="first">Index of the column to begin with.</param>
    /// <param name="step">1 to search to the right, -1 to the left.</param>
    /// <param name="skipsButtons">Whether to leave out columns of buttons, which have no title for the focus.</param>
    public int FindShownColumn(int first, int step, bool skipsButtons = false)
    {
        for (var column = first; column >= 0 && column < Cells.Count; column += step)
        {
            var cell = Cells[column];
            var isSkipped = skipsButtons && cell.IsButton;

            if (!isSkipped && !cell.IsHidden && cell.Place.Width > 0)
            {
                return column;
            }
        }

        return -1;
    }

    /// <summary>Moves the focus to a title, or leaves it in place with -1.</summary>
    private void FocusColumn(Ui ui, int column)
    {
        if (column >= 0)
        {
            FocusedColumn = column;
        }

        ShowFocusedColumn(ui);
        ui.Layers.Tooltip.FollowFocus(ui);
    }

    /// <summary>Scrolls as little as possible to show the focused title.</summary>
    private void ShowFocusedColumn(Ui ui) => ShowColumn(ui, GetFocusedColumn());

    /// <summary>Scrolls as little as possible to show a column. One that is too wide shows from the left.</summary>
    public void ShowColumn(Ui ui, int column)
    {
        var title = Cells[column].Place;
        var left = title.Left - ContentPlace.Left + ShownOffset;
        var smallestOffset = left + title.Width - ContentPlace.Width;
        var offset = Math.Min(Math.Max(Scrollbar.Offset, smallestOffset / Scale.Factor), left / Scale.Factor);
        Scrollbar.MoveTo(ui, offset);
    }

    public override void ClearResult() => ChosenColumn = null;

    public override void Draw(Painter painter)
    {
        var theme = Theme.Current;

        if (IsForReading)
        {
            painter.Box(Place, theme.AppSoft);
            painter.Box(Place with { Height = painter.LineWidth }, theme.Border);
            painter.Box(Place with { Width = painter.LineWidth }, theme.Border);
        }

        painter.Box(Rectangle.FromLTRB(Place.Left, Place.Bottom - painter.LineWidth, Place.Right, Place.Bottom), theme.Border);
    }
}
