using ValveResourceFormat.UI.Text;

namespace ValveResourceFormat.App.Main;

/// <summary>Content of an inner tab, prepared in the background and without any controls.</summary>
internal abstract record ViewerContent
{
    /// <summary>Creates the view of the content, on the UI thread.</summary>
    public abstract View CreateView(Tab tab);

    /// <summary>Text that can't be edited.</summary>
    /// <param name="Document">Text with the lines, created in the background.</param>
    public sealed record Text(TextDocument Document) : ViewerContent
    {
        public override View CreateView(Tab tab) => new TextView(tab, Document);
    }

    /// <summary>Bytes as hexadecimal digits and characters.</summary>
    /// <param name="Bytes">Bytes that no longer change.</param>
    public sealed record HexDump(ReadOnlyMemory<byte> Bytes) : ViewerContent
    {
        public override View CreateView(Tab tab) => new HexView(tab, Bytes);
    }
}
