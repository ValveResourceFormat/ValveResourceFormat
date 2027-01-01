namespace ValveResourceFormat.UI.Controls;

/// <summary>Scroll position of one list in its <see cref="ListRows"/>, which moves along when rows come and go. UI thread only.</summary>
public sealed class ListPlace
{
    /// <summary>Index of the first visible row at the end of any scrolling, plus the hidden part of the row. The list scrolls to a new value, which ends <see cref="KeptRow"/>.</summary>
    internal double TopRow
    {
        get;
        set
        {
            field = value;
            KeptRow = null;
        }
    }

    /// <summary>
    /// Value of <see cref="TopRow"/> that another <see cref="Size"/> brings back. Differs in the middle of a line, and where the list ends too early.
    /// Null after the user has scrolled, and once the rows have changed.
    /// </summary>
    internal double? KeptRow { get; set; }

    /// <summary>Sizes of the last layout in pixels. Two lists that share the place in turns have different ones.</summary>
    internal (int RowHeight, int RowsPerLine, int Height) Size { get; set; }

    /// <summary>Whether the user has pressed, opened or closed a row in the list. New rows then leave the first visible one in place.</summary>
    internal bool IsTouched { get; set; }

    /// <summary>Index of the row that the mouse has pressed last, or -1 for none and after the row was removed.</summary>
    internal int PressedRow { get; set; } = -1;

    /// <summary>Visible rows of the last layout, from top to bottom.</summary>
    internal List<ShownRow> ShownRows { get; } = [];

    /// <summary>Transition of the picture after the user has opened or closed a row in the list.</summary>
    internal RowFolding Folding { get; } = new();

    /// <summary>Whether the next build of the list scrolls to the focused row.</summary>
    internal bool MustShowFocused { get; set; }

    /// <summary>Index of the row that the next build of the list scrolls to, or -1 for none.</summary>
    internal int RowToShow { get; set; } = -1;

    /// <summary>Whether the next build of the list ends a drag that selects rows.</summary>
    internal bool MustEndDrag { get; set; }

    /// <summary>First visible item before a search, with the hidden part of the row. Null for the start.</summary>
    internal (object Item, double HiddenPart)? Saved { get; set; }

    /// <summary>Letters typed so far, without a longer pause between them.</summary>
    internal string TypedText { get; set; } = string.Empty;

    /// <summary>Time of the last letter in <see cref="TypedText"/>.</summary>
    internal TimeSpan TypedTime { get; set; }

    /// <summary>Scrolls to the start, where new rows show until the user scrolls or uses a row. The next letter begins another text.</summary>
    internal void ScrollToStart()
    {
        TopRow = 0;
        IsTouched = false;
        TypedText = string.Empty;
    }

    /// <summary>Forgets the pressed and visible rows, so that a click does nothing until the next layout. Also ends a drag that selects rows.</summary>
    internal void ForgetShownRows()
    {
        PressedRow = -1;
        KeptRow = null;
        ShownRows.Clear();
        MustEndDrag = true;
    }

    /// <summary>Keeps the indices of the pressed and visible rows, and of <see cref="RowToShow"/>, on their rows. Ends the transition of <see cref="Folding"/>.</summary>
    /// <param name="move">Function that returns the new index of a row, or -1 for a removed one.</param>
    internal void MoveIndices(Func<int, int> move)
    {
        PressedRow = PressedRow < 0 ? -1 : move(PressedRow);
        RowToShow = RowToShow < 0 ? -1 : move(RowToShow);

        for (var i = 0; i < ShownRows.Count; i++)
        {
            var shown = ShownRows[i];
            ShownRows[i] = shown with { Row = shown.Row < 0 ? -1 : move(shown.Row) };
        }

        Folding.End();
    }

    /// <summary>Scrolls along with the first visible row, or with the next one that is not removed.</summary>
    /// <param name="move">Function that returns the new index of a row, or -1 for a removed one.</param>
    /// <param name="count">Number of rows before the change.</param>
    internal void MoveTopRow(Func<int, int> move, int count)
    {
        for (var row = (int)TopRow; row < count; row++)
        {
            var moved = move(row);

            if (moved >= 0)
            {
                TopRow = Math.Max(TopRow + moved - row, 0);
                return;
            }
        }

        ScrollToStart();
    }
}
