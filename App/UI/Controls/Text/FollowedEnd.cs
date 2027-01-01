using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Text;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Keeps the end of a growing text in view, until the user scrolls up or selects something.</summary>
/// <param name="rows">Rows of a new text.</param>
/// <param name="selection">Caret and selection of the text.</param>
/// <param name="scrollbar">Vertical scrollbar of the text.</param>
internal sealed class FollowedEnd(DocumentRows rows, TextSelection selection, Scrollbar scrollbar)
{
    /// <summary>Offset of the scrollbar after the last update.</summary>
    private double Offset;

    /// <summary>Number of lines when the caret last went to the end.</summary>
    private int LineCount;

    /// <summary>Whether the text stays at the end. Scrolling to the end sets this again.</summary>
    public bool IsAttached { get; set; } = true;

    /// <summary>Follows the end after a layout, and after the scrolling to the caret.</summary>
    /// <param name="ui">Builder of the window.</param>
    /// <param name="lastRange">Range of the scrollbar before the layout.</param>
    /// <param name="isHeld">Whether a mouse button is held on the text or scrollbar. The first update after the release catches up.</param>
    public void Update(Ui ui, double lastRange, bool isHeld)
    {
        if (scrollbar.Offset == scrollbar.Range)
        {
            IsAttached = true;
        }
        else if (scrollbar.Offset != Offset)
        {
            // The user has scrolled to the last end that showed, while new lines arrived
            IsAttached = scrollbar.Offset > Offset && scrollbar.Offset > lastRange - 1;
        }

        Offset = scrollbar.Offset;

        if (!IsAttached || isHeld)
        {
            return;
        }

        if (selection.HasSelection)
        {
            IsAttached = false;
            return;
        }

        if (LineCount != rows.Document.LineCount)
        {
            LineCount = rows.Document.LineCount;
            selection.MoveTo(rows.Document.End, extends: false);
        }

        if (scrollbar.Offset != scrollbar.Range)
        {
            scrollbar.MoveTo(ui, scrollbar.Range, isSmooth: scrollbar.Range == lastRange);
            Offset = scrollbar.Offset;
        }
    }
}
