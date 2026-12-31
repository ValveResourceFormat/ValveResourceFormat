using System.Threading;

namespace ValveResourceFormat.UI.Syntax;

/// <summary>
/// Checkpoints of a <see cref="Lexer"/> at even distances in a text, from which the tokens of any place are found quickly.
/// Checkpoints don't belong to lines, because a line can be as long as the whole text.
/// </summary>
/// <param name="language">Language of the text.</param>
/// <param name="text">Whole text.</param>
/// <param name="lineStarts">Index in the text of the first character of each line.</param>
internal sealed class LexerStates(SyntaxLanguage language, ReadOnlyMemory<char> text, List<int> lineStarts)
{
    /// <summary>Number of characters between two checkpoints.</summary>
    public const int Distance = 1024;

    /// <summary>The first place between two tokens at or behind each multiple of <see cref="Distance"/>.</summary>
    private readonly LexerCheckpoint[] Checkpoints = new LexerCheckpoint[text.Length / Distance + 1];

    /// <summary>Number of <see cref="Checkpoints"/> that are found. The start of the text always is.</summary>
    private int Count = 1;

    /// <summary>Held while finding checkpoints, because a cancelled job can still run when the next one begins.</summary>
    private readonly Lock Finding = new();

    /// <summary>Search for the blocks up to the last checkpoint, or up to the end of the text once complete.</summary>
    private readonly FoldFinder FoldFinder = language.CreateFoldFinder(text, lineStarts);

    /// <summary>Whether all checkpoints and blocks are found.</summary>
    public bool IsComplete
    {
        get => Volatile.Read(ref field);
        private set => Volatile.Write(ref field, value);
    }

    /// <summary>Blocks that can fold, in the part of the text that is read.</summary>
    public TextFolds Folds => FoldFinder.Folds;

    /// <summary>Finds the next checkpoints. Can be called on any thread, while others read the text.</summary>
    /// <param name="length">Number of characters to read.</param>
    /// <param name="cancellationToken">Token that stops the work.</param>
    public void FindNext(int length, CancellationToken cancellationToken)
    {
        lock (Finding)
        {
            if (IsComplete)
            {
                return;
            }

            var count = Count;
            var end = Math.Min(count + length / Distance, Checkpoints.Length);
            var lexer = new Lexer(language, text.Span, Checkpoints[count - 1], []);

            while (count < end)
            {
                cancellationToken.ThrowIfCancellationRequested();

                while (lexer.Position < count * Distance)
                {
                    ReadToken(ref lexer);
                }

                Checkpoints[count] = lexer.Checkpoint;
                count++;

                // Readers may use the checkpoint from here on
                Volatile.Write(ref Count, count);
            }

            if (count == Checkpoints.Length)
            {
                while (lexer.Position < text.Length)
                {
                    ReadToken(ref lexer);
                }

                FoldFinder.Finish();
                IsComplete = true;
            }
        }
    }

    private void ReadToken(ref Lexer lexer)
    {
        var start = lexer.Position;
        lexer.MoveNext();
        FoldFinder.Read(lexer.Kind, start, lexer.Position);
    }

    /// <summary>Creates a lexer that starts a little before a place. Behind the last known checkpoint, the lexer finds no tokens.</summary>
    /// <param name="index">Index of the place in the text.</param>
    public Lexer Read(int index)
    {
        var known = Checkpoints.AsSpan(0, Volatile.Read(ref Count));
        var last = Math.Min(index / Distance, known.Length - 1);

        // A token can reach over several checkpoints
        while (known[last].Position > index)
        {
            last--;
        }

        // A closer behind the last known checkpoint can be too far away to search
        var end = known.Length == Checkpoints.Length ? text.Length : known[^1].Position;
        return new Lexer(language, text.Span[..end], known[last], known);
    }
}
