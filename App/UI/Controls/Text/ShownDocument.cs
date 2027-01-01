using System.Threading.Tasks;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Syntax;
using ValveResourceFormat.UI.Text;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Folds, selection and scroll position of a <see cref="TextPanel"/>, which start over with another text.</summary>
internal sealed class ShownDocument
{
    /// <summary>Number of characters that <see cref="FindColorsAsync"/> reads between two frames.</summary>
    private const int ReadAtOnce = 16 * 1024 * 1024;

    /// <summary>Text that the rest belongs to. Weak, because the viewer can outlive the text.</summary>
    private readonly WeakReference<TextDocument> Document;

    /// <summary>Job that finds the colors, or null.</summary>
    private readonly Job? Coloring;

    public DocumentRows Rows { get; }

    /// <summary>Caret and selection.</summary>
    public TextSelection Selection { get; }

    public MatchingBrackets Brackets { get; } = new();

    public ScrollbarPair Scrollbars { get; } = new();

    public FirstVisibleRow FirstRow { get; }

    /// <summary>End of the text, for a viewer that follows new lines.</summary>
    public FollowedEnd End { get; }

    /// <summary>Whether the left button is held since a press on the text or a line number.</summary>
    public bool IsSelecting { get; set; }

    /// <summary>Line whose number was pressed, from which a drag selects whole lines, or null.</summary>
    public int? FirstLine { get; set; }

    /// <summary>Whether the drag has scrolled since the press. The selection then follows the text to the resting pointer in each painted build.</summary>
    public bool HasDragScrolled { get; set; }

    /// <summary>How the next painted build scrolls to the caret, or null to stay in place.</summary>
    public (bool StartsAtLeft, bool IsSmooth)? CaretScroll { get; set; }

    /// <summary>Whether the next painted build brings the selection to the middle.</summary>
    public bool CentersSelection { get; set; }

    /// <summary>Shows a text from the start, and finds the rest of the colors and folds in the background.</summary>
    /// <param name="document">Text to show.</param>
    /// <param name="jobs">Owner of the search for the colors, or null.</param>
    public ShownDocument(TextDocument document, JobOwner? jobs)
    {
        Document = new WeakReference<TextDocument>(document);
        Rows = new DocumentRows(document);
        Selection = new TextSelection(Rows);
        FirstRow = new FirstVisibleRow(Rows, Scrollbars.Vertical);
        End = new FollowedEnd(Rows, Selection, Scrollbars.Vertical);

        var states = document.GetIncompleteStates();

        if (states.Length > 0)
        {
            Coloring = jobs?.Start("Color text", job => FindColorsAsync(states, job));
        }
    }

    /// <summary>Whether the state belongs to a text.</summary>
    public bool Shows(TextDocument document) => Document.TryGetTarget(out var shown) && shown == document;

    /// <summary>Stops the background work before another text shows.</summary>
    public void Stop()
    {
        Coloring?.Cancel();
        Brackets.Clear();
        Rows.StopCounting();
    }

    /// <summary>Reads in pieces, because each frame between them shows the colors that are found.</summary>
    private async Task FindColorsAsync(LexerStates[] blocks, Job job)
    {
        foreach (var states in blocks)
        {
            while (!states.IsComplete)
            {
                await job.Run(() => states.FindNext(ReadAtOnce, job.Token));
            }
        }

        // Brackets that were still out of reach
        Brackets.Clear();
    }
}
