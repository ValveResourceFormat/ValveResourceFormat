using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;
using ValveResourceFormat.UI.Text;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Search in the text of a text viewer, with a button, a bar and shortcuts.</summary>
internal sealed class TextFinder
{
    /// <param name="Search">Text to find.</param>
    /// <param name="Document">Text to search.</param>
    /// <param name="Selection">Selection from which the search starts.</param>
    /// <param name="IsBackwards">Whether to find the match before the selection.</param>
    private sealed record Request(TextSearch Search, TextDocument Document, TextRange Selection, bool IsBackwards);

    /// <summary>Page of the bar, which moves the focus to the field.</summary>
    private readonly Page Bar = new();

    /// <summary>Text to find, or a regex.</summary>
    private string Text = string.Empty;

    private bool MatchesCase;
    private bool MatchesWord;
    private bool IsRegex;

    /// <summary>Whether the bar shows.</summary>
    private bool IsOpen;

    /// <summary>Search that runs or whose <see cref="Match"/> has not shown yet, or null.</summary>
    private Request? Running;

    /// <summary>Job of the last search, or null before the first one.</summary>
    private Job? Searching;

    /// <summary>Match that the viewer has not shown yet, or null.</summary>
    private TextRange? Match;

    /// <summary>Text that says why there is no match, or empty.</summary>
    private string Message = string.Empty;

    /// <summary>Builds the button above the vertical scrollbar, which the open bar replaces. Hidden where the button would cover the line numbers.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="text">Text whose selection becomes the text to find.</param>
    public void BuildButton(Ui ui, TextPanel text, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        if (IsOpen)
        {
            return;
        }

        var numbersWidth = (int)MathF.Ceiling(text.GetNumbersWidth(ui.Scale) / ui.Scale.Factor);

        using (ui.OpenContainer(new LayoutStyle { Arrangement = Arrangement.Row, Width = Sizing.Grow, AlignX = Alignment.End }))
        using (ui.OpenContainer(new LayoutStyle { Padding = new Edges(numbersWidth, 0, 0, 0), HideOrder = 1 }))
        {
            if (ui.Add<FindButton>(Role.Button, "Find", file, line, FindButton.Style).IsClicked)
            {
                Open(text);
            }
        }
    }

    /// <summary>Builds the bar while it is open, asks for the shortcuts, and shows a new match.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="text">Text to search, which is the main control of its page.</param>
    public void Build(Ui ui, TextPanel text)
    {
        if (ui.Shortcut(new(Key.F, Ctrl: true)))
        {
            Open(text);
        }

        if (ui.Shortcut(new(Key.F3), repeats: true))
        {
            FindAgain(text, isBackwards: false);
        }

        if (ui.Shortcut(new(Key.F3, Shift: true), repeats: true))
        {
            FindAgain(text, isBackwards: true);
        }

        if (IsOpen && ui.Shortcut(new(Key.Escape)))
        {
            Close(text);
        }

        if (IsOpen)
        {
            using (ui.Page(Bar))
            {
                BuildBar(ui, text);
            }
        }

        if (Match is { } match)
        {
            Cancel();
            text.Show(ui, match);
        }
    }

    private void BuildBar(Ui ui, TextPanel text)
    {
        // Not only with a click on the button, because a held key repeats the search
        if (ui.Shortcut(new(Key.Enter), repeats: true))
        {
            Find(text, isBackwards: false);
        }

        if (ui.Shortcut(new(Key.Enter, Shift: true), repeats: true))
        {
            Find(text, isBackwards: true);
        }

        using (ui.Column(hasSpacing: true))
        {
            if (Message.Length > 0)
            {
                // Above the buttons, which stay under the pointer because the bar grows upwards
                ui.Label(Message, wraps: true);
            }

            using (ui.Row(wraps: true, hasSpacing: true))
            {
                BuildControls(ui, text);
            }
        }
    }

    private void BuildControls(Ui ui, TextPanel text)
    {
        var isChanged = false;

        using (ui.Row("Find:"))
        {
            ui.NextIsMain();
            isChanged |= ui.TextField("", ref Text);
        }

        isChanged |= ui.Checkbox("Match case", ref MatchesCase);
        isChanged |= ui.Checkbox("Match whole word", ref MatchesWord);
        isChanged |= ui.Checkbox("Regex", ref IsRegex);

        if (isChanged)
        {
            Cancel();
        }

        if (ui.Button("Find next"))
        {
            Find(text, isBackwards: false);
        }

        if (ui.Button("Close"))
        {
            Close(text);
        }
    }

    /// <summary>Opens the bar with the selected text, or with the last one. In the open bar, the typed text stays.</summary>
    private void Open(TextPanel text)
    {
        var takesSelection = !IsOpen || text.IsFocused;
        IsOpen = true;
        Bar.FocusMain();

        if (takesSelection && text.GetTextToFind() is { } selected && selected != Text)
        {
            Text = selected;
            Cancel();
        }
    }

    /// <summary>Closes the bar and cancels the search. The text and the options stay for the next time.</summary>
    private void Close(TextPanel text)
    {
        IsOpen = false;
        Cancel();
        text.Page!.FocusMain();
    }

    /// <summary>Removes the message, and starts a running search again. Call when the viewer has another text.</summary>
    public void Restart(TextPanel text)
    {
        var last = Running;
        Cancel();

        if (last != null)
        {
            Find(text, last.IsBackwards);
        }
    }

    /// <summary>Cancels the search, and removes the message.</summary>
    private void Cancel()
    {
        Searching?.Cancel();
        Running = null;
        Match = null;
        Message = string.Empty;
    }

    /// <summary>Searches for the text of the bar, or opens the bar before the first search.</summary>
    private void FindAgain(TextPanel text, bool isBackwards)
    {
        if (IsOpen || Searching != null)
        {
            Find(text, isBackwards);
        }
        else
        {
            Open(text);
        }
    }

    /// <summary>Starts a search in place of the one that runs. A held key doesn't start the same one again.</summary>
    private void Find(TextPanel text, bool isBackwards)
    {
        var request = new Request(new TextSearch(Text, MatchesCase, MatchesWord, IsRegex), text.Document, text.SelectedRange, isBackwards);

        if (Text.Length == 0 || request == Running)
        {
            return;
        }

        Cancel();
        Running = request;
        Searching = text.Page!.Jobs?.Start("Find text", job => FindAsync(request, job));
    }

    private async Task FindAsync(Request request, Job job)
    {
        var document = request.Document.Copy();

        try
        {
            Match = await job.Run(() => request.Search.Find(document, request.Selection, request.IsBackwards, job.Token));

            if (Match == null)
            {
                ShowMessage("Not found");
            }
        }
        catch (Exception e) when (e is RegexParseException or RegexMatchTimeoutException)
        {
            // A cancelled search can still run into the time limit
            job.ThrowIfCancelled();
            ShowMessage(e.Message);
        }
    }

    /// <summary>Ends the search with a message in the bar, which opens for it without the focus.</summary>
    private void ShowMessage(string message)
    {
        Running = null;
        Message = message;
        IsOpen = true;
    }
}
