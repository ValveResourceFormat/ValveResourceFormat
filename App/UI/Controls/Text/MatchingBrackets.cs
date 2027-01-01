using System.Threading.Tasks;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Text;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Finds the brackets that belong to the caret of a text, in the background.</summary>
internal sealed class MatchingBrackets
{
    /// <summary>Time that the caret rests before the search, so that a held key starts none.</summary>
    private static readonly TimeSpan RestTime = TimeSpan.FromMilliseconds(100);

    /// <summary>Caret of the last search, or null.</summary>
    private TextPlace? Caret;

    private Job? Search;

    /// <summary>Places of the first kind of brackets of the language, or null.</summary>
    public (TextPlace Opener, TextPlace Closer)? First { get; private set; }

    /// <summary>Places of the second kind of brackets of the language, or null.</summary>
    public (TextPlace Opener, TextPlace Closer)? Second { get; private set; }

    /// <summary>Searches again after the caret has moved. Call in each build.</summary>
    /// <param name="document">Text with the caret.</param>
    /// <param name="caret">Place of the caret, or null to find no brackets.</param>
    /// <param name="jobs">Owner of the search, or null.</param>
    public void Update(TextDocument document, TextPlace? caret, JobOwner? jobs)
    {
        if (caret == Caret)
        {
            return;
        }

        Clear();
        Caret = caret;

        if (caret is { } place && jobs != null && document.HasBrackets(place.Line))
        {
            Start(document.Copy(), place, jobs);
        }
    }

    // Apart from Update, where the callback would allocate in each build
    private void Start(TextDocument document, TextPlace caret, JobOwner jobs)
        => Search = jobs.Start("Find brackets", job => FindAsync(document, caret, job));

    /// <summary>Forgets the brackets, and makes the next <see cref="Update"/> search again.</summary>
    public void Clear()
    {
        Search?.Cancel();
        Caret = null;
        First = null;
        Second = null;
    }

    private async Task FindAsync(TextDocument document, TextPlace caret, Job job)
    {
        await job.Delay(RestTime);
        First = await job.Run(() => document.FindBrackets(caret, pair: 0, job.Token));
        Second = await job.Run(() => document.FindBrackets(caret, pair: 1, job.Token));
    }
}
