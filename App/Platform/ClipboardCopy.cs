using System.Threading.Tasks;

namespace ValveResourceFormat.App.Platform;

/// <summary>Text waiting to be copied to the clipboard. Main thread only.</summary>
internal sealed class ClipboardCopy(string text)
{
    public string Text { get; } = text;

    public int Attempts { get; set; }

    /// <summary>Error of the last attempt after too many, or null.</summary>
    public string? Error { get; set; }

    /// <summary>Gets an ended task, which has failed when all attempts did.</summary>
    public Task GetResult() => Error == null ? Task.CompletedTask : Task.FromException(new InvalidOperationException(Error));
}
