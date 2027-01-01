using System.Globalization;
using ValveResourceFormat.App.Main;

namespace ValveResourceFormat.App.FileTypes;

/// <summary>Viewer that says why a file can't be shown.</summary>
/// <param name="message">Text for the user.</param>
internal sealed class MessageViewer(string message) : IViewer
{
    /// <summary>Creates the viewer for a file that doesn't fit into an array.</summary>
    /// <param name="length">Size of the file in bytes.</param>
    public static MessageViewer CreateForLargeFile(long length)
        => new(string.Create(CultureInfo.InvariantCulture, $"The file is {length:N0} bytes, which is too large to display."));

    public View CreateView(Tab tab) => new MessageView(tab, message);
}
