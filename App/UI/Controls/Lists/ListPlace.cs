namespace ValveResourceFormat.UI.Controls;

/// <summary>Scroll position of one list in its <see cref="ListRows"/>, which moves along when rows come and go. UI thread only.</summary>
public sealed class ListPlace
{
    /// <summary>Index of the first visible row at the end of any scrolling, plus the hidden part of the row. The list scrolls to a new value.</summary>
    internal double TopRow { get; set; }

    /// <summary>Whether the user has pressed, opened or closed a row in the list. New rows then leave the first visible one in place.</summary>
    internal bool IsTouched { get; set; }

    /// <summary>Index of the row that the mouse has pressed last, or -1 for none and after the row was removed.</summary>
    internal int PressedRow { get; set; } = -1;

    /// <summary>Indices of the visible rows of the last layout, from top to bottom. -1 for a row that was removed since.</summary>
    internal List<int> ShownRows { get; } = [];

    /// <summary>Whether the next build of the list scrolls to the focused row.</summary>
    internal bool MustShowFocused { get; set; }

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

    /// <summary>Forgets the pressed and visible rows, so that a click does nothing until the next layout.</summary>
    internal void ForgetShownRows()
    {
        PressedRow = -1;
        ShownRows.Clear();
    }

    /// <summary>Keeps the indices of the pressed and visible rows on their rows.</summary>
    /// <param name="move">Function that returns the new index of a row, or -1 for a removed one.</param>
    internal void MoveIndices(Func<int, int> move)
    {
        PressedRow = PressedRow < 0 ? -1 : move(PressedRow);

        for (var i = 0; i < ShownRows.Count; i++)
        {
            ShownRows[i] = ShownRows[i] < 0 ? -1 : move(ShownRows[i]);
        }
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
