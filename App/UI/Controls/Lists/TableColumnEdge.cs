using System.Drawing;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Right edge of a column. A drag moves it like a splitter, unless <see cref="TableHeader.CanResize"/> is false. A double click fits the column to the visible rows.</summary>
internal sealed class TableColumnEdge : Control
{
    /// <summary>Distance to both sides in which the edge takes the pointer, in pixels at 100% scale.</summary>
    public const int Reach = Theme.SmallSpacing;

    /// <summary>Layout without a width. <see cref="PointerPlace"/> reaches over both columns beside the edge.</summary>
    public static readonly LayoutStyle Style = new() { Width = Sizing.Fixed(0), Height = Sizing.Grow };

    /// <summary>Title of the column.</summary>
    public TableHeaderCell Cell { get; set; } = null!;

    /// <summary>Drag since the last press. Null for an edge that can't move, and after a double click, which must not end with another width.</summary>
    private TableColumnResize? Resize;

    /// <summary>X of the press in pixels of the window.</summary>
    private int PressedX;

    private TableHeader Header => Cell.Header;

    /// <summary>Part of the header that the column takes, from 0 to 1.</summary>
    public override NumberInRange? NumberInRange
        => new NumberInRange(Cell.Place.Width / (double)Math.Max(Header.Place.Width, 1), Smallest: 0, Largest: 1, IsWhole: false);

    public override bool TakesFocus => false;

    public override bool DragsOutside => true;

    public override bool IsInteractive => true;

    public override PointerShape PointerShape => PointerShape.ResizeHorizontal;

    /// <summary>Place of the edge and its <see cref="Reach"/>. Leaves room for the edge before a narrow column, and more when only that edge can move.</summary>
    public override Rectangle PointerPlace
    {
        get
        {
            var reach = Scale.ToPixels(Reach);
            var place = Rectangle.Inflate(Place, reach, 0);
            var left = Cell.Place.Left;
            var next = Header.FindNext(Cell);
            var areBothNarrow = next != null && Cell.Place.Width <= Cell.SmallestWidth && next.Place.Width <= next.SmallestWidth;

            if (areBothNarrow || !Header.CanResize(Cell))
            {
                left += reach;
            }

            return Rectangle.FromLTRB(Math.Max(place.Left, left), place.Top, place.Right, place.Bottom);
        }
    }

    public override bool OnInput(Ui ui, in InputEvent input)
    {
        switch (input.Kind)
        {
            case InputKind.ButtonPressed when input.IsDoubleClick:
                Resize = null;
                Header.FitWidth(ui, Cell);
                return true;

            case InputKind.ButtonPressed:
                Resize = Header.CanResize(Cell) ? new TableColumnResize(Cell) : null;
                PressedX = input.Position.X;
                return false;

            case InputKind.PointerMoved:
                Resize?.MoveTo(input.Position.X - PressedX);
                return false;

            case InputKind.KeyPressed when input.Key == Key.Escape && Resize != null:
                Resize.Undo();
                return true;

            default:
                return false;
        }
    }

    public override bool OnAction(Ui ui, ControlAction action, string? value)
    {
        if (action != ControlAction.Set || !Header.CanResize(Cell) || !EditedNumber.TryParse(value, isWhole: false, out var part))
        {
            return false;
        }

        var width = (int)Math.Round(part * Header.Place.Width);
        new TableColumnResize(Cell).MoveTo(width - Cell.Place.Width);
        return true;
    }
}
