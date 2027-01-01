using System.Threading;
using System.Threading.Tasks;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Text;

namespace ValveResourceFormat.App.Main;

/// <summary>Content of an inner tab, prepared in the background and without any controls.</summary>
internal abstract record ViewerContent
{
    /// <summary>Creates the view of the content, on the UI thread.</summary>
    public abstract View CreateView(Tab tab);

    /// <summary>Prepares content on a separate thread, and creates the view.</summary>
    /// <param name="tab">Tab that owns the view.</param>
    /// <param name="job">Job that loads the view.</param>
    /// <param name="getContent">Function that prepares the content.</param>
    public static async Task<View> OpenAsync(Tab tab, Job job, Func<CancellationToken, ViewerContent> getContent)
    {
        var content = await job.RunLong(() => getContent(job.Token));
        return content.CreateView(tab);
    }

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

    /// <summary>Values to read and copy.</summary>
    /// <param name="Items">Item of each row, equal only to itself. Nobody changes the array.</param>
    /// <param name="Columns">Columns from left to right.</param>
    public sealed record Table<T>(T[] Items, TableColumn<T>[] Columns) : ViewerContent where T : notnull
    {
        public override View CreateView(Tab tab) => new TableView<T>(tab, Items, Columns);
    }
}
