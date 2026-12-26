namespace ValveResourceFormat.App.Main;

/// <summary>Loaded file of a <see cref="Tab"/>. Created and loaded on the thread pool.</summary>
internal interface IViewer : IDisposable
{
    /// <summary>Creates the view of the file, on the UI thread.</summary>
    View CreateView(Tab tab);
}
