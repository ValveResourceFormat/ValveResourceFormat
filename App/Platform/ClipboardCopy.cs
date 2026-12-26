namespace ValveResourceFormat.App.Platform;

/// <summary>Text waiting to be copied to the clipboard. Main thread only.</summary>
internal sealed class ClipboardCopy(string text)
{
    public string Text { get; } = text;

    public int Attempts { get; set; }
}
