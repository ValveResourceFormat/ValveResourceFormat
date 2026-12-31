namespace ValveResourceFormat.UI.Syntax;

/// <summary>Finds the elements of XML, from the start tag to the end tag with the same name.</summary>
/// <param name="text">Whole text.</param>
/// <param name="lineStarts">Index in the text of the first character of each line.</param>
internal sealed class ElementFoldFinder(ReadOnlyMemory<char> text, List<int> lineStarts) : FoldFinder(lineStarts)
{
    /// <summary>Line in which the current tag begins.</summary>
    private int TagLine;

    /// <summary>Whether the current tag begins with <c>&lt;/</c>.</summary>
    private bool IsEndTag;

    /// <summary>Hash of the element name in the current tag, or null outside of a tag and in <c>&lt;?xml&gt;</c> or <c>&lt;!DOCTYPE&gt;</c>.</summary>
    private int? Name;

    /// <summary>Whether the next name is the one of the element.</summary>
    private bool IsBeforeName;

    public override void Read(TokenKind kind, int start, int end)
    {
        var token = text.Span[start..end];

        switch (kind)
        {
            case TokenKind.TagBracket when token is "<" or "</":
                TagLine = GetLine(start);
                IsEndTag = token.Length > 1;
                IsBeforeName = true;
                Name = null;
                break;

            case TokenKind.TagName when IsBeforeName:
                IsBeforeName = false;
                Name = token[0] == '!' ? null : string.GetHashCode(token, StringComparison.Ordinal);
                break;

            case TokenKind.TagBracket:
                if (Name is { } name && token is ">")
                {
                    FinishTag(name, GetLine(start));
                }

                IsBeforeName = false;
                Name = null;
                break;

            default:
                break;
        }
    }

    private void FinishTag(int name, int line)
    {
        if (IsEndTag)
        {
            Close(name, line);
        }
        else
        {
            Open(name, line, TagLine);
        }
    }
}
