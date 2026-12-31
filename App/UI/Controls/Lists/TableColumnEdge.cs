using System.Drawing;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Right edge of a column. A drag changes the width of the column, and a double click fits the width to the visible rows.</summary>
internal sealed class TableColumnEdge : Control
{
    /// <summary>Layout without a width. <see cref="PointerPlace"/> reaches over both columns beside the edge.</summary>
    public static readonly LayoutStyle Style = new() { Width = Sizing.Fixed(0), Height = Sizing.Grow };

    /// <summary>Title of the column.</summary>
    public TableHeaderCell Cell { get; set; } = null!;

    /// <summary>Whether the pointer changes the width since the press. Not after a double click, which must not end with another width.</summary>
    private bool IsDragged;

    /// <summary>X of the press in pixels of the window.</summary>
    private int PressedX;

    /// <summary>Width of the column in pixels at the press.</summary>
    private int PressedPixels;

    /// <summary>Width that the user had set before the press, or null for none.</summary>
    private float? PressedWidth;

    private TableHeader Header => Cell.Header;

    /// <summary>Part of the header that the column takes, from 0 to 1.</summary>
    public override NumberInRange? NumberInRange
        => new NumberInRange(Cell.Place.Width / (double)Math.Max(Header.Place.Width, 1), Smallest: 0, Largest: 1, IsWhole: false);

    public override bool TakesFocus => false;

    public override bool DragsOutside => true;

    public override bool IsInteractive => true;

    public override PointerShape PointerShape => PointerShape.ResizeHorizontal;

    public override Rectangle PointerPlace => Rectangle.Inflate(Place, Scale.ToPixels(Theme.SmallSpacing), 0);

    public override bool OnInput(Ui ui, in InputEvent input)
    {
        switch (input.Kind)
        {
            case InputKind.ButtonPressed when input.IsDoubleClick:
                IsDragged = false;
                Header.FitWidth(ui, Cell);
                return true;

            case InputKind.ButtonPressed:
                IsDragged = true;
                PressedX = input.Position.X;
                PressedPixels = Cell.Place.Width;
                PressedWidth = Header.GetWidth(Cell.Column);
                return false;

            case InputKind.PointerMoved when IsDragged:
                Header.SetWidth(Cell, PressedPixels + input.Position.X - PressedX);
                return false;

            case InputKind.KeyPressed when input.Key == Key.Escape && IsDragged:
                Header.RestoreWidth(Cell, PressedWidth);
                return true;

            default:
                return false;
        }
    }

    public override bool OnAction(Ui ui, ControlAction action, string? value)
    {
        if (action != ControlAction.Set || !EditedNumber.TryParse(value, isWhole: false, out var part))
        {
            return false;
        }

        Header.SetWidth(Cell, (int)Math.Round(part * Header.Place.Width));
        return true;
    }
}
