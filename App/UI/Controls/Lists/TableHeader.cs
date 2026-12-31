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

    /// <summary>Widths from the user in pixels at 100% scale, by <see cref="TableHeaderCell.Column"/>. The layout sets all others.</summary>
    private readonly Dictionary<object, float> Widths = [];

    /// <summary>Titles of the current build, from left to right.</summary>
    public List<TableHeaderCell> Cells { get; } = [];

    /// <summary>Rows below the header.</summary>
    public ListControl? List { get; set; }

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

    /// <summary>Smallest width in pixels at which the header doesn't scroll, without the columns that hide.</summary>
    public int SmallestWidth { get; private set; }

    /// <summary>Whether the mouse holds a <see cref="TableColumnEdge"/>.</summary>
    private bool HasHeldEdge;

    /// <summary>Index of the title that Enter presses, unless a narrow table hides that column.</summary>
    private int FocusedColumn;

    /// <summary>Index of the title that Enter pressed, or null. Set only for the build that returns the result.</summary>
    public int? ChosenColumn { get; private set; }

    public override bool TakesFocus => true;

    public override Control FocusedPart => Cells[GetFocusedColumn()];

    /// <summary>Forgets the columns of the last build. Call before the first <see cref="Add"/>.</summary>
    public void Begin()
    {
        Cells.Clear();
        SmallestWidth = Scale.ToPixels(Theme.ScrollbarWidth);
        HasHeldEdge = false;
    }

    /// <summary>Gets the turn in which a column is hidden. A width from the user keeps all columns, or a wider one would hide the others.</summary>
    public int GetHideOrder(int hideOrder) => Widths.Count == 0 ? hideOrder : 0;

    /// <summary>Adds the next column of the build, after both controls were updated.</summary>
    public void Add(TableHeaderCell cell, TableColumnEdge edge, int hideOrder)
    {
        Cells.Add(cell);
        HasHeldEdge |= edge.IsHeld;

        if (hideOrder == 0)
        {
            SmallestWidth += cell.FullWidth;
        }
    }

    /// <summary>Gets the width that the user has set in pixels at 100% scale, or null for none.</summary>
    public float? GetWidth(object column) => Widths.TryGetValue(column, out var width) ? width : null;

    /// <summary>Sets the width of a column in pixels.</summary>
    public void SetWidth(TableHeaderCell cell, int pixels) => Widths[cell.Column] = Math.Max(pixels, cell.SmallestWidth) / Scale.Factor;

    /// <summary>Sets the result of <see cref="GetWidth"/> again.</summary>
    public void RestoreWidth(TableHeaderCell cell, float? width)
    {
        if (width == null)
        {
            Widths.Remove(cell.Column);
        }
        else
        {
            Widths[cell.Column] = width.Value;
        }
    }

    /// <summary>Makes a column as wide as the title and the longest text of the visible rows need.</summary>
    public void FitWidth(Ui ui, TableHeaderCell cell)
        => SetWidth(cell, Math.Max(cell.TitleWidth, List!.MeasureColumn(ui, Cells.IndexOf(cell))));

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

        if (input is not { Kind: InputKind.KeyPressed, Modifiers: KeyModifiers.None })
        {
            return false;
        }

        var column = GetFocusedColumn();

        switch (input.Key)
        {
            case Key.Left:
                FocusColumn(ui, FindShownColumn(column - 1, step: -1));
                return true;

            case Key.Right:
                FocusColumn(ui, FindShownColumn(column + 1, step: 1));
                return true;

            case Key.Home:
                FocusColumn(ui, FindShownColumn(0, step: 1));
                return true;

            case Key.End:
                FocusColumn(ui, FindShownColumn(Cells.Count - 1, step: -1));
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

    /// <summary>Gets <see cref="FocusedColumn"/>, or the closest column before it that is not hidden.</summary>
    private int GetFocusedColumn()
    {
        var column = Math.Min(FocusedColumn, Cells.Count - 1);
        return Math.Max(FindShownColumn(column, step: -1), 0);
    }

    /// <summary>Finds the first column that is not hidden, or returns -1.</summary>
    /// <param name="first">Index of the column to begin with.</param>
    /// <param name="step">1 to search to the right, -1 to the left.</param>
    private int FindShownColumn(int first, int step)
    {
        for (var column = first; column >= 0 && column < Cells.Count; column += step)
        {
            if (!Cells[column].IsHidden)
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

    /// <summary>Scrolls as little as possible to show the focused title. One that is too wide shows from the left.</summary>
    private void ShowFocusedColumn(Ui ui)
    {
        var title = FocusedPart.Place;
        var left = title.Left - ContentPlace.Left + ShownOffset;
        var smallestOffset = left + title.Width - ContentPlace.Width;
        var offset = Math.Min(Math.Max(Scrollbar.Offset, smallestOffset / Scale.Factor), left / Scale.Factor);
        Scrollbar.MoveTo(ui, offset);
    }

    public override void ClearResult() => ChosenColumn = null;

    public override void Draw(Painter painter)
        => painter.Box(Rectangle.FromLTRB(Place.Left, Place.Bottom - painter.LineWidth, Place.Right, Place.Bottom), Theme.Current.Border);
}
