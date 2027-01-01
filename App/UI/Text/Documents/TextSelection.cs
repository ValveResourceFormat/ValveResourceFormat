using ValveResourceFormat.UI.Syntax;

namespace ValveResourceFormat.UI.Text;

/// <summary>Caret and selection in a <see cref="TextDocument"/>.</summary>
/// <param name="rows">Rows between which the caret moves.</param>
internal sealed class TextSelection(DocumentRows rows)
{
    private TextDocument Document => rows.Document;

    /// <summary>Fixed end of the selection. Equals <see cref="Caret"/> without a selection.</summary>
    private TextPlace Anchor;

    /// <summary>Cell that the caret keeps while moving over shorter lines, or null after any other move.</summary>
    private long? WantedCell;

    /// <summary>Place of the caret, which is the moving end of the selection.</summary>
    public TextPlace Caret { get; private set; }

    public TextPlace Start => Anchor < Caret ? Anchor : Caret;

    public TextPlace End => Anchor < Caret ? Caret : Anchor;

    public bool HasSelection => Anchor != Caret;

    /// <summary>Selects the text between two places.</summary>
    /// <param name="anchor">End that stays when the selection is extended.</param>
    /// <param name="caret">End that moves.</param>
    public void Select(TextPlace anchor, TextPlace caret)
    {
        Anchor = anchor;
        Caret = caret;
        WantedCell = null;
    }

    /// <summary>Moves the caret.</summary>
    /// <param name="place">New place.</param>
    /// <param name="extends">Whether to extend the selection to the new place, or to end the selection.</param>
    public void MoveTo(TextPlace place, bool extends)
    {
        var anchor = extends ? GetAnchorFor(place) : place;
        Select(anchor, place);
    }

    /// <summary>Gets <see cref="Anchor"/>, or the end of the folded block around it that is farther from a new caret.</summary>
    private TextPlace GetAnchorFor(TextPlace caret)
    {
        // The block can be folded after the selection has begun inside
        if (rows.GetFolded(Anchor.Line) is not { } fold)
        {
            return Anchor;
        }

        return caret > Anchor ? new TextPlace(fold.Start, 0) : Document.GetLineEnd(fold.End);
    }

    /// <summary>Extends the selection to a place, or over the whole block for a place in a folded one.</summary>
    public void ExtendTo(TextPlace place)
    {
        if (rows.GetFolded(place.Line) is { } fold)
        {
            place = Anchor.Line <= fold.Start ? Document.GetLineEnd(fold.End) : new TextPlace(fold.Start, 0);
        }

        MoveTo(place, extends: true);
    }

    public void SelectAll() => Select(default, Document.End);

    /// <summary>Selects the word that touches a place, with the caret behind the word. Without such a word, only moves the caret.</summary>
    public void SelectWord(TextPlace place)
    {
        var line = Document.GetLine(place.Line);
        Select(place with { Column = line.GetWordStart(place.Column) }, place with { Column = line.GetWordEnd(place.Column) });
    }

    /// <summary>Selects a block of lines. The indentation of the first one is left out.</summary>
    public void SelectBlock(TextFold fold)
    {
        var start = new TextPlace(fold.Start, Document.GetLine(fold.Start).GetSpaceEnd(0));
        Select(start, Document.GetLineEnd(fold.End));
    }

    /// <summary>
    /// Selects whole lines without the last line break, and folded lines together with the one that shows.
    /// The caret is at the end only when <paramref name="last"/> is below.
    /// </summary>
    /// <param name="first">Line where the selection begins.</param>
    /// <param name="last">Line where the selection ends, which can be above.</param>
    public void SelectLines(int first, int last)
    {
        var start = new TextPlace(Math.Min(first, last), 0);
        var endLine = Math.Max(first, last);
        var end = Document.GetLineEnd(rows.GetFolded(endLine)?.End ?? endLine);

        if (last > first)
        {
            Select(start, end);
        }
        else
        {
            Select(end, start);
        }
    }

    /// <summary>Moves the caret to the left, or to the start of a selection that ends there.</summary>
    /// <param name="byWord">Whether to move by a word or by a character.</param>
    /// <param name="extends">Whether to extend the selection.</param>
    public void MoveLeft(bool byWord, bool extends)
    {
        var place = byWord ? GetPreviousWord() : GetPreviousPlace(Caret);

        if (!extends && Caret > Anchor)
        {
            place = Anchor;
        }

        MoveTo(place, isBelow: false, extends);
    }

    /// <summary>Moves the caret to the right, or to the end of a selection that ends there.</summary>
    /// <inheritdoc cref="MoveLeft"/>
    public void MoveRight(bool byWord, bool extends)
    {
        var place = byWord ? GetNextWord() : GetNextPlace(Caret);

        if (!extends && Caret < Anchor)
        {
            place = Anchor;
        }

        MoveTo(place, isBelow: true, extends);
    }

    /// <summary>Moves the caret, or stays when only folded lines are in the direction.</summary>
    /// <param name="place">New place, which can be in a folded block.</param>
    /// <param name="isBelow">Whether to go on below the block, or above.</param>
    /// <param name="extends">Whether to extend the selection.</param>
    private void MoveTo(TextPlace place, bool isBelow, bool extends)
    {
        var line = rows.FindUnfoldedLine(place.Line, isBelow);

        if (line == null)
        {
            place = Caret;
        }
        else if (line != place.Line)
        {
            place = isBelow ? new TextPlace(line.Value, 0) : Document.GetLineEnd(line.Value);
        }

        MoveTo(place, extends);

        // The end of a selection can be in a folded block
        LeaveFolded();
    }

    /// <summary>Moves the caret out of a folded block with <see cref="MoveBeside"/>. A selection stays.</summary>
    public void LeaveFolded()
    {
        if (!HasSelection && rows.GetFolded(Caret.Line) is { } fold)
        {
            MoveBeside(fold);
        }
    }

    /// <summary>Moves the caret to the start of the line below a folded block, or else of the one above.</summary>
    public void MoveBeside(TextFold fold)
    {
        var line = rows.FindUnfoldedLine(fold.Start, isBelow: true) ?? rows.FindUnfoldedLine(fold.Start, isBelow: false);

        // The whole text can be folded
        MoveTo(new TextPlace(line ?? fold.Start, 0), extends: false);
    }

    /// <summary>Gets the place a character to the left, which can be the end of the line above.</summary>
    private TextPlace GetPreviousPlace(TextPlace place)
    {
        if (place.Column > 0)
        {
            return place with { Column = Document.GetLine(place.Line).GetPreviousColumn(place.Column) };
        }

        if (place.Line == 0)
        {
            return place;
        }

        return Document.GetLineEnd(place.Line - 1);
    }

    /// <summary>Gets the place a character to the right, which can be the start of the line below.</summary>
    private TextPlace GetNextPlace(TextPlace place)
    {
        var line = Document.GetLine(place.Line);

        if (place.Column < line.Text.Length)
        {
            return place with { Column = line.GetNextColumn(place.Column) };
        }

        return place.Line == Document.LineCount - 1 ? place : new TextPlace(place.Line + 1, 0);
    }

    /// <summary>Gets the start of the word before the caret. Stops at the start of an indented line, and at the end of the line above.</summary>
    private TextPlace GetPreviousWord()
    {
        var line = Document.GetLine(Caret.Line);
        var column = line.GetSpaceStart(Caret.Column);
        var wordStart = line.GetWordStart(column);

        if (wordStart < column || (column == 0 && Caret.Column > 0))
        {
            return Caret with { Column = wordStart };
        }

        return GetPreviousPlace(Caret with { Column = column });
    }

    /// <summary>Gets the start of the next word. Stops at the end of a line, and at the first word of the line below.</summary>
    private TextPlace GetNextWord()
    {
        var place = Caret;
        var line = Document.GetLine(place.Line);
        var isAtEnd = place.Column == line.Text.Length;

        if (isAtEnd)
        {
            place = GetNextPlace(place);
            line = Document.GetLine(place.Line);
        }

        var spaceEnd = line.GetSpaceEnd(place.Column);

        if (isAtEnd || spaceEnd > place.Column)
        {
            return place with { Column = spaceEnd };
        }

        var end = line.GetWordEnd(place.Column);

        if (end == place.Column)
        {
            end = line.GetNextColumn(place.Column);
        }

        return place with { Column = line.GetSpaceEnd(end) };
    }

    /// <summary>Moves the caret to the row above, or to the upper end of a selection over several lines. Changes nothing in the first row.</summary>
    public void MoveUp(bool extends)
    {
        if (!extends && Caret.Line > Anchor.Line)
        {
            MoveTo(Anchor, isBelow: false, extends: false);
            return;
        }

        if (rows.GetRow(Caret) > 0)
        {
            MoveByRows(-1, extends);
        }
    }

    /// <summary>Moves the caret to the row below, or to the lower end of a selection over several lines. Changes nothing in the last row.</summary>
    public void MoveDown(bool extends)
    {
        if (!extends && Caret.Line < Anchor.Line)
        {
            MoveTo(Anchor, isBelow: true, extends: false);
            return;
        }

        if (rows.GetRow(Caret) < rows.RowCount - 1)
        {
            MoveByRows(1, extends);
        }
    }

    /// <summary>Moves the caret up or down, to the closest place below or above in the grid. Goes over folded blocks.</summary>
    /// <param name="count">Number of rows, negative for up.</param>
    /// <param name="extends">Whether to extend the selection.</param>
    public void MoveByRows(int count, bool extends)
    {
        var cell = WantedCell ?? rows.GetCell(Caret);
        var target = Math.Clamp(rows.GetRow(Caret) + count, 0, rows.RowCount - 1);
        var place = rows.GetPlace(target, cell);
        var isDown = count > 0;

        if (rows.GetFolded(place.Line) != null)
        {
            // A folded block at the end of the text stops the caret in front
            var line = rows.FindUnfoldedLine(place.Line, isDown) ?? rows.FindUnfoldedLine(place.Line, !isDown);

            if (line == null)
            {
                return;
            }

            var closest = line.Value > place.Line ? new TextPlace(line.Value, 0) : Document.GetLineEnd(line.Value);
            place = rows.GetPlace(rows.GetRow(closest), cell);
        }

        MoveTo(place, extends);
        WantedCell = cell;
    }

    /// <summary>Moves the caret behind the indentation of the line, or from there and from the indentation to the start.</summary>
    public void MoveToLineStart(bool extends)
    {
        var indentation = Document.GetLine(Caret.Line).GetSpaceEnd(0);
        var column = Caret.Column > indentation ? indentation : 0;
        MoveTo(Caret with { Column = column }, isBelow: false, extends);
    }

    public void MoveToLineEnd(bool extends) => MoveTo(Document.GetLineEnd(Caret.Line), isBelow: true, extends);
}
