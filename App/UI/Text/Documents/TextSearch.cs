using System.Text.RegularExpressions;
using System.Threading;

namespace ValveResourceFormat.UI.Text;

/// <summary>Text or regex that is searched in a <see cref="TextDocument"/>. Each line is searched alone, so no match goes over a line break.</summary>
/// <param name="Text">Text to find, or the regex.</param>
/// <param name="MatchesCase">Whether upper and lower case differ.</param>
/// <param name="MatchesWord">Whether only a whole word counts.</param>
/// <param name="IsRegex">Whether the text is a regex.</param>
internal sealed record TextSearch(string Text, bool MatchesCase, bool MatchesWord, bool IsRegex)
{
    /// <summary>Longest time for a match in a line, after which <see cref="Regex"/> throws.</summary>
    private static readonly TimeSpan LineLimit = TimeSpan.FromSeconds(1);

    /// <summary>Finds the closest match behind or before a selection, and goes on at the other end of the text.</summary>
    /// <param name="document">Text to search, which gets no more lines.</param>
    /// <param name="selection">Range that is left out unless there is no other match.</param>
    /// <param name="isBackwards">Whether to search before the selection.</param>
    /// <param name="cancellationToken">Token that stops the search between two lines.</param>
    /// <returns>Range of the match, or null when the text has none.</returns>
    /// <exception cref="RegexParseException">The regex has an error.</exception>
    /// <exception cref="RegexMatchTimeoutException">The search of a line took too long.</exception>
    public TextRange? Find(TextDocument document, TextRange selection, bool isBackwards, CancellationToken cancellationToken)
    {
        var regex = CreateRegex();
        return isBackwards
            ? FindPrevious(regex, document, selection, cancellationToken)
            : FindNext(regex, document, selection, cancellationToken);
    }

    private Regex CreateRegex()
    {
        var pattern = IsRegex ? Text : Regex.Escape(Text);

        if (MatchesWord)
        {
            pattern = $@"\b(?:{pattern})\b";
        }

        var options = MatchesCase ? RegexOptions.CultureInvariant : RegexOptions.CultureInvariant | RegexOptions.IgnoreCase;
        return new Regex(pattern, options, LineLimit);
    }

    private static TextRange? FindNext(Regex regex, TextDocument document, TextRange selection, CancellationToken cancellationToken)
    {
        var match = FindFirst(regex, document, selection.End);

        if (match == selection)
        {
            // An empty match is found again at the same place
            match = null;
            var line = document.GetLine(selection.End.Line);

            if (selection.End.Column < line.Text.Length)
            {
                match = FindFirst(regex, document, selection.End with { Column = line.GetNextColumn(selection.End.Column) });
            }
        }

        // The last line is the first one again, from the start
        for (var i = 1; i <= document.LineCount && match == null; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var line = (selection.End.Line + i) % document.LineCount;
            match = FindFirst(regex, document, new TextPlace(line, 0));
        }

        return match;
    }

    private static TextRange? FindPrevious(Regex regex, TextDocument document, TextRange selection, CancellationToken cancellationToken)
    {
        var match = FindLast(regex, document, selection.Start.Line, selection, cancellationToken);

        // The last line is the first one again, up to the end
        for (var i = 1; i <= document.LineCount && match == null; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var line = (selection.Start.Line - i + document.LineCount) % document.LineCount;
            match = FindLast(regex, document, line, before: null, cancellationToken);
        }

        return match;
    }

    /// <summary>Finds the first match of a line at or behind a place.</summary>
    private static TextRange? FindFirst(Regex regex, TextDocument document, TextPlace start)
    {
        foreach (var match in regex.EnumerateMatches(document.GetLine(start.Line).Text, start.Column))
        {
            return CreateRange(start.Line, match);
        }

        return null;
    }

    /// <summary>Finds the last match of a line, or the last one that ends before a range.</summary>
    private static TextRange? FindLast(Regex regex, TextDocument document, int line, TextRange? before, CancellationToken cancellationToken)
    {
        TextRange? last = null;

        foreach (var match in regex.EnumerateMatches(document.GetLine(line).Text))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var range = CreateRange(line, match);

            // An empty match is found again at the same place
            if (range == before || range.End > before?.Start)
            {
                break;
            }

            last = range;
        }

        return last;
    }

    private static TextRange CreateRange(int line, ValueMatch match)
        => new(new TextPlace(line, match.Index), new TextPlace(line, match.Index + match.Length));
}
