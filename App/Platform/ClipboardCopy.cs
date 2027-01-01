using System.Threading.Tasks;

namespace ValveResourceFormat.App.Platform;

/// <summary>Text or picture waiting to be copied to the clipboard. Main thread only.</summary>
/// <param name="number">Number of the copy, higher than those of older copies.</param>
/// <param name="tryCopy">Callback that tries the copy once, and returns an error message or null.</param>
internal sealed class ClipboardCopy(int number, Func<string?> tryCopy)
{
    public int Number { get; } = number;

    public Func<string?> TryCopy { get; } = tryCopy;

    public int Attempts { get; set; }

    /// <summary>Error of the last attempt after too many, or null.</summary>
    public string? Error { get; set; }

    /// <summary>Gets an ended task, which has failed when all attempts did.</summary>
    public Task GetResult() => Error == null ? Task.CompletedTask : Task.FromException(new InvalidOperationException(Error));
}
