namespace ValveResourceFormat.UI.Syntax;

/// <summary>Finds the blocks between brackets, and optionally the comments over several lines.</summary>
/// <param name="text">Whole text.</param>
/// <param name="lineStarts">Index in the text of the first character of each line.</param>
/// <param name="language">Language that knows which tokens have brackets.</param>
/// <param name="pairs">Brackets that make a block.</param>
/// <param name="foldsComments">Whether comments between <c>/*</c> and <c>*/</c> make a block too.</param>
internal sealed class BracketFoldFinder(ReadOnlyMemory<char> text, List<int> lineStarts, SyntaxLanguage language, BracketPair[] pairs, bool foldsComments = false) : FoldFinder(lineStarts)
{
    private const string CommentOpener = "/*";
    private const string CommentCloser = "*/";

    /// <summary>Kind of a comment for <see cref="FoldFinder.Open"/>. Brackets have their opener.</summary>
    private const int CommentBlock = 0;

    /// <summary>Whether the last token was a part of a comment that goes on.</summary>
    private bool IsInComment;

    public override void Read(TokenKind kind, int start, int end)
    {
        if (kind == TokenKind.Comment && foldsComments)
        {
            ReadComment(start, end);
            return;
        }

        if (language.GetBrackets(kind) is not { } characters)
        {
            return;
        }

        var token = text.Span[start..end];
        var position = 0;

        while (true)
        {
            var distance = token[position..].IndexOfAny(characters);

            if (distance < 0)
            {
                break;
            }

            position += distance;
            ReadBracket(token[position], GetLine(start + position));
            position++;
        }
    }

    private void ReadBracket(char character, int line)
    {
        foreach (var pair in pairs)
        {
            if (character == pair.Opener)
            {
                Open(pair.Opener, line, line);
            }
            else if (character == pair.Closer)
            {
                Close(pair.Opener, line);
            }
        }
    }

    /// <summary>Reads a comment, or a part of a long one.</summary>
    private void ReadComment(int start, int end)
    {
        var token = text.Span[start..end];

        if (!IsInComment)
        {
            if (!token.StartsWith(CommentOpener))
            {
                return;
            }

            var line = GetLine(start);
            Open(CommentBlock, line, line);
            IsInComment = true;
            token = token[CommentOpener.Length..];
        }

        if (token.EndsWith(CommentCloser))
        {
            Close(CommentBlock, GetLine(end - 1));
            IsInComment = false;
        }
    }
}
