using ValveResourceFormat.App.Main;

namespace ValveResourceFormat.App.FileTypes;

/// <summary>Viewer that says why a file can't be shown.</summary>
/// <param name="message">Text for the user.</param>
internal sealed class MessageViewer(string message) : IViewer
{
    public View CreateView(Tab tab) => new MessageView(tab, message);
}
