using System.Drawing;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;
using ValveResourceFormat.UI.Text;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Open list of a dropdown. <see cref="ListRows.Selected"/> is the highlighted row, and <see cref="DropdownBox.Choose"/> reports a row to the view.</summary>
internal sealed class DropdownList : ListControl
{
    /// <summary>Largest number of rows that show without scrolling.</summary>
    private const int LargestRowCount = 30;

    public static LayoutStyle GetPopupStyle(Ui ui) => new()
    {
        Height = new Sizing(Grows: false, Largest: GetHeight(ui, LargestRowCount)),
        Padding = new Edges(Theme.SmallSpacing),
        ScrollsY = true,
    };

    /// <summary><see cref="Layers.MenuCount"/> of the popup that the list shows.</summary>
    private int MenuNumber;

    /// <summary>Width of the longest row in pixels.</summary>
    private int LongestRow;

    /// <summary>Items that <see cref="LongestRow"/> belongs to. Null while a fallback font is missing, which changes the width.</summary>
    private IReadOnlyList<string>? MeasuredItems;

    private DropdownBox Box => (DropdownBox)Parent!;

    /// <summary>Space before an item below a header, in pixels.</summary>
    private int ItemIndent => Box.Rows.Headers == null ? 0 : Scale.ToPixels(Theme.Spacing);

    protected override bool CutsMiddle(int row) => ItemText.IsPath(Box.Rows.Items[row]);

    public override bool TakesFocus => false;

    public override bool TakesFocusAt(Point position) => false;

    public override bool TakesButton(MouseButton button) => button == MouseButton.Left;

    protected override void OnLeftOut() => MeasuredItems = null;

    /// <summary>Updates the rows, and shows the chosen one when the list has just opened. Call in each build.</summary>
    public void UpdateRows(Ui ui)
    {
        Update(ui, Box.Rows);

        if (MenuNumber != ui.Layers.MenuCount)
        {
            MenuNumber = ui.Layers.MenuCount;
            ShowFromStart(ui);
        }

        if (MeasuredItems != Box.Rows.Items)
        {
            MeasureLongestRow(ui.Fonts);
        }
    }

    /// <summary>Forgets the last time that the list was open, and shows the chosen row.</summary>
    private void ShowFromStart(Ui ui)
    {
        MeasuredItems = null;
        RowsPlace.TypedText = string.Empty;

        // The release of the click that opens the list must not find the old rows
        RowsPlace.ForgetShownRows();
        Reset();

        if (Rows.Selected >= 0)
        {
            ShowRows(ui, Rows.Selected, count: 1, isSmooth: false);
        }
    }

    private void MeasureLongestRow(Fonts fonts)
    {
        var items = Box.Rows.Items;
        var fontSize = Scale.ToFontPixels(TextSize.Normal);
        var longest = 0;
        var isComplete = true;

        for (var i = 0; i < items.Count; i++)
        {
            var text = fonts.Shape(items[i]);
            longest = Math.Max(longest, text.Measure(fontSize, int.MaxValue).Width);
            isComplete &= text.IsComplete;
        }

        LongestRow = longest + ItemIndent + 2 * Scale.ToPixels(Theme.SmallSpacing);
        MeasuredItems = isComplete ? items : null;
    }

    /// <summary>Measures a list that is as wide as the longest row, and never narrower than the box.</summary>
    public override Measurement Measure(int width)
    {
        var boxWidth = Box.Place.Width - 2 * Scale.ToPixels(Theme.SmallSpacing);
        return base.Measure(width) with { Width = Math.Max(LongestRow, boxWidth) };
    }

    /// <summary>Highlights the row at a position, if there is one.</summary>
    /// <returns>Whether another row was highlighted before.</returns>
    public bool Highlight(Point position)
    {
        var row = FindRow(position);

        if (row < 0 || row == Rows.Selected || !Rows.CanSelect(row))
        {
            return false;
        }

        Rows.SelectRow(row);
        return true;
    }

    /// <summary>Chooses the row at a position.</summary>
    /// <returns>Whether there is a row.</returns>
    public bool ChooseAt(Ui ui, Point position)
    {
        var row = FindRow(position);

        if (row < 0 || !Rows.CanSelect(row))
        {
            return false;
        }

        Box.Choose(ui, row);
        return true;
    }

    protected override void ClickRow(Ui ui, int row, in InputEvent input)
    {
        if (Rows.CanSelect(row))
        {
            Box.Choose(ui, row);
        }
    }

    protected override bool PressKey(Ui ui, in InputEvent input)
    {
        var isPlain = input.Modifiers == KeyModifiers.None;

        switch (input.Key)
        {
            case Key.Escape or Key.F4 when isPlain:
            case Key.Down when input.Modifiers == KeyModifiers.Alt:
                if (!input.IsRepeat)
                {
                    ui.Layers.Close();
                }

                return true;

            case Key.Tab when !input.HasCommandModifier:
                Box.Choose(ui, Rows.Selected, passesKeyOn: true);
                return true;

            // A space can also belong to the typed text
            case Key.Enter when isPlain:
            case Key.Space when isPlain && !IsTyping(input.Time):
                if (!input.IsRepeat)
                {
                    Box.Choose(ui, Rows.Selected);
                }

                return true;

            default:
                return base.PressKey(ui, input);
        }
    }

    public override bool OnRowAction(Ui ui, ControlAction action, int row)
        => action == ControlAction.Select ? Box.OnRowAction(ui, action, row) : base.OnRowAction(ui, action, row);

    public override void ClearResult() => Box.ClearResult();

    public override void Draw(Painter painter)
    {
        var theme = Theme.Current;

        painter.PopupFrame(Place, theme.AppSoft, theme.Border, Theme.LargeRadius);
        base.Draw(painter);
    }

    /// <summary>Fills headers and the highlighted row. <see cref="Highlight"/> already moves that row with the pointer.</summary>
    protected override void DrawFill(Painter painter, int row, Rectangle place, bool isPointed)
    {
        if (!Rows.CanSelect(row))
        {
            painter.Box(place, Theme.Current.Border, Theme.RowRadius);
        }
        else if (row == Rows.Selected)
        {
            painter.Box(place, Theme.Current.Accent, Theme.RowRadius);
        }
    }

    protected override void DrawContent(Painter painter, int row, Rectangle place)
    {
        var indent = Rows.CanSelect(row) ? ItemIndent : 0;
        DrawCell(painter, row, column: 0, Rectangle.FromLTRB(place.Left + indent, place.Top, place.Right, place.Bottom));
    }
}
