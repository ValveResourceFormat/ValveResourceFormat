namespace Source2Viewer.Platform;

/// <summary>A text on its way to the clipboard. Belongs to the main thread.</summary>
internal sealed class ClipboardCopy(string text)
{
    public string Text { get; } = text;

    /// <summary>How often the copy was tried.</summary>
    public int Attempts { get; set; }
}
