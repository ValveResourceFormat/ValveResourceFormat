using System.Threading.Tasks;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.Main;

/// <summary>Content of a <see cref="Tab"/>. UI thread only.</summary>
/// <param name="tab">Tab that owns the view.</param>
internal abstract class View(Tab tab) : IAsyncDisposable
{
    protected Tab Tab { get; } = tab;

    /// <summary>Builds the controls into <see cref="Tab.Page"/>. An error ends the view, and the tab shows the error.</summary>
    public abstract void Build(Ui ui);

    /// <summary>Frees the content after the last build and after all jobs of the tab.</summary>
    public virtual ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
