using System.Threading.Tasks;

namespace ValveResourceFormat.App.Main;

/// <summary>Loaded file of a <see cref="Tab"/>. Created and loaded in the background. Disposing ends once no thread reads the file any more.</summary>
internal interface IViewer : IAsyncDisposable
{
    /// <summary>Creates the view of the file, on the UI thread.</summary>
    View CreateView(Tab tab);

    /// <summary>Frees nothing by default, for a viewer that keeps no file open.</summary>
    ValueTask IAsyncDisposable.DisposeAsync() => ValueTask.CompletedTask;
}
