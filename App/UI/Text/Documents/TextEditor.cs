namespace ValveResourceFormat.UI.Text;

/// <summary>Text on one line with a caret, a selection and one step of undo.</summary>
internal sealed class TextEditor
{
    /// <summary>Default of <see cref="MaxLength"/>.</summary>
    public const int DefaultMaxLength = 32767;

    /// <summary>Length of the longest text that the user can type or paste.</summary>
    public int MaxLength { get; set; } = DefaultMaxLength;

    /// <summary>Start of the last change.</summary>
    private int ChangeStart;

    /// <summary>Text that the last change has removed.</summary>
    private string RemovedText = string.Empty;

    /// <summary>Length of the text that the last change has inserted at <see cref="ChangeStart"/>.</summary>
    private int InsertedLength;

    /// <summary>Whether <see cref="Undo"/> has reversed the last change. The next insertion or deletion then starts a new one.</summary>
    private bool IsUndone;

    public string Text { get; private set; } = string.Empty;

    /// <summary>Index of the character behind the caret, which is the moving end of the selection.</summary>
    public int Caret { get; private set; }

    /// <summary>Fixed end of the selection. Equals <see cref="Caret"/> without a selection.</summary>
    private int Anchor;

    public int SelectionStart => Math.Min(Anchor, Caret);

    public int SelectionEnd => Math.Max(Anchor, Caret);

    public bool HasSelection => Anchor != Caret;

    public string SelectedText => Text[SelectionStart..SelectionEnd];

    /// <summary>Replaces the whole text from code, after which there is nothing to undo.</summary>
    public void SetText(string text)
    {
        Text = text;
        Select(text.Length, text.Length);
        ForgetChange();
    }

    private void ForgetChange()
    {
        ChangeStart = 0;
        RemovedText = string.Empty;
        InsertedLength = 0;
        IsUndone = false;
    }

    private void Select(int anchor, int caret)
    {
        Anchor = anchor;
        Caret = caret;
    }

    public void SelectAll() => Select(0, Text.Length);

    /// <summary>Selects all words from one index to another, with the caret at the end that belongs to <paramref name="last"/>.</summary>
    public void SelectWords(int first, int last)
    {
        // The end of the text belongs to the last word
        var firstCharacter = Math.Min(Math.Min(first, last), Text.Length - 1);
        var start = TextBoundaries.GetPreviousWord(Text, firstCharacter + 1);

        // A key can shorten the text during the drag
        var lastCharacter = Math.Min(Math.Max(first, last), Text.Length);
        var end = TextBoundaries.GetNextWord(Text, lastCharacter);

        if (last < first)
        {
            Select(end, start);
        }
        else
        {
            Select(start, end);
        }
    }

    /// <summary>Moves the caret.</summary>
    /// <param name="index">Index of the character behind the new place.</param>
    /// <param name="extends">Whether to extend the selection to the new place, or to end the selection.</param>
    public void MoveTo(int index, bool extends)
    {
        var anchor = extends ? Anchor : index;
        Select(anchor, index);
    }

    /// <summary>Moves the caret to the left, or to the left end of a selection that ends.</summary>
    /// <param name="byWord">Whether to move by a word or by a character.</param>
    /// <param name="extends">Whether to extend the selection.</param>
    public void MoveLeft(bool byWord, bool extends)
    {
        var endsSelection = HasSelection && !extends && !byWord;
        var index = endsSelection ? SelectionStart : GetPrevious(byWord);
        MoveTo(index, extends);
    }

    /// <summary>Moves the caret to the right, or to the right end of a selection that ends.</summary>
    /// <inheritdoc cref="MoveLeft"/>
    public void MoveRight(bool byWord, bool extends)
    {
        var endsSelection = HasSelection && !extends && !byWord;
        var index = endsSelection ? SelectionEnd : GetNext(byWord);
        MoveTo(index, extends);
    }

    private int GetPrevious(bool byWord)
        => byWord ? TextBoundaries.GetPreviousWord(Text, Caret) : TextBoundaries.GetPreviousCharacter(Text, Caret);

    private int GetNext(bool byWord)
        => byWord ? TextBoundaries.GetNextWord(Text, Caret) : TextBoundaries.GetNextCharacter(Text, Caret);

    /// <summary>Removes the selection, or without one the character or word before the caret.</summary>
    public void DeleteLeft(bool byWord)
    {
        if (!HasSelection)
        {
            MoveTo(GetPrevious(byWord), extends: true);
        }

        DeleteSelection();
    }

    /// <summary>Removes the selection, or without one the character or word behind the caret.</summary>
    public void DeleteRight(bool byWord)
    {
        if (!HasSelection)
        {
            MoveTo(GetNext(byWord), extends: true);
        }

        DeleteSelection();
    }

    public void DeleteSelection()
    {
        if (!HasSelection)
        {
            return;
        }

        if (IsUndone)
        {
            ForgetChange();
        }

        var start = SelectionStart;
        var removed = SelectedText;

        if (InsertedLength == 0 && start + removed.Length == ChangeStart)
        {
            // Extend the last deletion to the left
            ChangeStart = start;
            RemovedText = removed + RemovedText;
        }
        else if (InsertedLength == 0 && start == ChangeStart)
        {
            RemovedText += removed;
        }
        else
        {
            ChangeStart = start;
            RemovedText = removed;
            InsertedLength = 0;
        }

        Text = Text.Remove(start, removed.Length);
        Select(start, start);
    }

    /// <summary>Replaces the selection with a text, and moves the caret behind that text.</summary>
    public void Insert(string text)
    {
        DeleteSelection();

        var room = Math.Max(MaxLength - Text.Length, 0);

        if (text.Length > room)
        {
            // Cut before the first character that doesn't fit completely
            text = text[..TextBoundaries.GetPreviousCharacter(text, room + 1)];
        }

        if (text.Length == 0)
        {
            return;
        }

        // Only text right behind the last change extends that change
        if (IsUndone || Caret != ChangeStart + InsertedLength)
        {
            ForgetChange();
            ChangeStart = Caret;
        }

        InsertedLength += text.Length;
        Text = Text.Insert(Caret, text);

        var end = Caret + text.Length;
        Select(end, end);
    }

    /// <summary>Takes the last change back and selects the restored text. A second call makes the change again.</summary>
    public void Undo()
    {
        if (RemovedText.Length == 0 && InsertedLength == 0)
        {
            return;
        }

        var restored = RemovedText;
        RemovedText = Text.Substring(ChangeStart, InsertedLength);
        Text = Text.Remove(ChangeStart, InsertedLength).Insert(ChangeStart, restored);
        InsertedLength = restored.Length;
        IsUndone = true;
        Select(ChangeStart, ChangeStart + restored.Length);
    }
}
