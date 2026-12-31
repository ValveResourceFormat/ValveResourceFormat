using System.Threading.Tasks;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.Main;

/// <summary>Content of a <see cref="Tab"/>, or of a tab in an <see cref="InnerTabsView"/>. UI thread only.</summary>
/// <param name="tab">Tab that owns the view.</param>
internal abstract class View(Tab tab) : IAsyncDisposable
{
    protected Tab Tab { get; } = tab;

    /// <summary>Key hints in the bottom panel while the view shows, read in each build. Return a static list.</summary>
    public virtual KeyHint[] KeyHints => AppKeyHints.All;

    /// <summary>Whether everything that the view shows is there, such as the first picture of a viewer. The loading panel covers the view until then.</summary>
    public virtual bool IsReady => true;

    /// <summary>Loads the rest of the content, which needs the view. The first <see cref="Build"/> comes after. An error shows in the tab.</summary>
    /// <param name="job">Job that loads the tab.</param>
    public virtual Task LoadAsync(Job job) => Task.CompletedTask;

    /// <summary>Builds the controls into <see cref="TabContent.Page"/>. An error ends the view, and the tab shows the error.</summary>
    public abstract void Build(Ui ui);

    /// <summary>Returns whether the user may close the tab, such as after a question about unsaved changes. An error keeps the tab open.</summary>
    /// <param name="job">Job for the question. The tab gets selected while the job waits.</param>
    public virtual Task<bool> ConfirmCloseAsync(Job job) => Task.FromResult(true);

    /// <summary>Frees the content after the last build and after all jobs of the tab.</summary>
    public virtual ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
