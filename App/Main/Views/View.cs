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

    /// <summary>Innermost view that shows, such as the one of the selected inner tab. Null while loading or after an error.</summary>
    public virtual View? ShownView => this;

    /// <summary>Whether the view shows the package of the tab.</summary>
    public virtual bool ShowsPackage => false;

    /// <summary>Quick previews inside of the view, which are in no <see cref="TabList"/>.</summary>
    public virtual IEnumerable<Tab> Previews => [];

    /// <summary>Whether the content of the tab fills the display, without the controls around.</summary>
    protected bool IsFullscreen => Tab.App.Windows[0].IsFullscreen;

    /// <summary>Key hints in the bottom panel while the view shows, read in each build. Return a static list.</summary>
    public virtual KeyHint[] KeyHints => AppKeyHints.All;

    /// <summary>Whether the user has muted the sound of the view, or null for a view that never has any.</summary>
    public virtual IValue<bool>? IsMuted => null;

    /// <summary>Label that replaces the one of the tab in the title of the window, or null.</summary>
    public virtual TabLabel? TitleLabel => null;

    /// <summary>Whether everything that the view shows is there, such as the first picture of a viewer. The loading panel covers the view until then.</summary>
    public virtual bool IsReady => true;

    /// <summary>Error that ended the content while the view was already there, or null. The next <see cref="Build"/> throws the same one.</summary>
    public virtual Exception? Error => null;

    /// <summary>Loads the rest of the content, which needs the view. The first <see cref="Build"/> comes after. An error shows in the tab.</summary>
    /// <param name="job">Job that loads the tab.</param>
    public virtual Task LoadAsync(Job job) => Task.CompletedTask;

    /// <summary>Starts what plays by itself in a quick preview. Called on the <see cref="ShownView"/> once the last preview is silent, also in a hidden tab.</summary>
    public virtual void Start()
    {
    }

    /// <summary>Ends the sound at once when the tab closes, before <see cref="DisposeAsync"/>. A view with others inside passes the call on.</summary>
    public virtual void Stop()
    {
    }

    /// <summary>Builds the controls into <see cref="TabContent.Page"/>. An error ends the view, and the tab shows the error.</summary>
    public abstract void Build(Ui ui);

    /// <summary>Returns whether the user may close the tab, such as after a question about unsaved changes. An error keeps the tab open.</summary>
    /// <param name="job">Job for the question. The tab gets selected while the job waits.</param>
    public virtual Task<bool> ConfirmCloseAsync(Job job) => Task.FromResult(true);

    /// <summary>Frees the content after the last build and after all jobs of the tab.</summary>
    public virtual ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
