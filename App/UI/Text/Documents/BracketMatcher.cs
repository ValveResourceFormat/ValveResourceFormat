using System.Threading;
using ValveResourceFormat.UI.Syntax;

namespace ValveResourceFormat.UI.Text;

/// <summary>Finds the pair of brackets that belongs to a caret in a <see cref="TextBlock"/>. Can take long in a long text.</summary>
internal static class BracketMatcher
{
    /// <summary>Number of characters that are searched before the next check for a cancel.</summary>
    private const int SearchedAtOnce = 256 * 1024;

    /// <summary>Finds the innermost pair around the caret, or without <see cref="SyntaxLanguage.MatchesAround"/> the pair with a bracket beside the caret.</summary>
    /// <param name="block">Text with a language.</param>
    /// <param name="caret">Index of the caret in the text.</param>
    /// <param name="pair">Brackets to find.</param>
    /// <param name="cancellationToken">Token that stops the search.</param>
    /// <returns>Indices of both brackets, or null.</returns>
    public static (int Opener, int Closer)? Find(TextBlock block, int caret, BracketPair pair, CancellationToken cancellationToken)
    {
        if (block.Language!.MatchesAround)
        {
            var opener = FindOpener(block, caret, pair, cancellationToken);
            return opener == null ? null : Join(opener, FindCloser(block, caret, pair, cancellationToken));
        }

        if (IsBracket(block, caret, pair.Opener))
        {
            return Join(caret, FindCloser(block, caret + 1, pair, cancellationToken));
        }

        if (IsBracket(block, caret - 1, pair.Closer))
        {
            return Join(FindOpener(block, caret - 1, pair, cancellationToken), caret - 1);
        }

        return null;
    }

    private static (int Opener, int Closer)? Join(int? opener, int? closer)
        => opener == null || closer == null ? null : (opener.Value, closer.Value);

    /// <summary>Whether a character is the given bracket, and outside of strings and comments.</summary>
    private static bool IsBracket(TextBlock block, int index, char bracket)
    {
        var text = block.Text;

        if (index < 0 || index >= text.Length || text[index] != bracket)
        {
            return false;
        }

        var reader = block.ReadBrackets(index, index + 1);
        return reader.MoveNext();
    }

    /// <summary>Finds the closer behind an index whose opener is before the index, or null.</summary>
    private static int? FindCloser(TextBlock block, int start, BracketPair pair, CancellationToken cancellationToken)
    {
        var openers = 0;

        while (start < block.Text.Length)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var end = (int)Math.Min((long)start + SearchedAtOnce, block.Text.Length);
            var reader = block.ReadBrackets(start, end);

            while (reader.MoveNext())
            {
                if (reader.Character == pair.Opener)
                {
                    openers++;
                }
                else if (reader.Character == pair.Closer)
                {
                    if (openers == 0)
                    {
                        return reader.Position;
                    }

                    openers--;
                }
            }

            start = end;
        }

        return null;
    }

    /// <summary>Finds the opener before an index whose closer is at or behind the index, or null.</summary>
    private static int? FindOpener(TextBlock block, int end, BracketPair pair, CancellationToken cancellationToken)
    {
        // Closers behind the searched part whose openers are not found yet
        var closers = 0;
        var openers = new Stack<int>();

        while (end > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var start = Math.Max(end - SearchedAtOnce, 0);
            var reader = block.ReadBrackets(start, end);
            var closersOfPart = 0;
            openers.Clear();

            while (reader.MoveNext())
            {
                if (reader.Character == pair.Opener)
                {
                    openers.Push(reader.Position);
                }
                else if (reader.Character == pair.Closer && !openers.TryPop(out _))
                {
                    closersOfPart++;
                }
            }

            while (closers > 0 && openers.TryPop(out _))
            {
                closers--;
            }

            if (openers.TryPop(out var opener))
            {
                return opener;
            }

            closers += closersOfPart;
            end = start;
        }

        return null;
    }
}
