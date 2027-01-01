#if DEBUG
using System.Drawing;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using ValveResourceFormat.App.Configuration;
using ValveResourceFormat.App.Drawing;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.App.Shell;
using ValveResourceFormat.App.Viewers;

namespace ValveResourceFormat.App.Mcp;

/// <summary>Finds the viewer that a tool acts on, and runs the work of the tool on the viewer thread. Any thread can call this class.</summary>
internal sealed class ViewerFinder(Application app, TabFinder tabFinder, ControlFinder controlFinder)
{
    /// <summary>Longest wait for all frames of one request.</summary>
    private static readonly TimeSpan FrameTimeout = TimeSpan.FromSeconds(30);

    /// <summary>Largest number of frames for one request, so that they fit into <see cref="FrameTimeout"/> and <c>pause</c> ends a step soon.</summary>
    public const int LargestFrameGroup = 64;

    /// <summary>Finds a tab and its first viewer, and waits for both to load. Doesn't select the tab.</summary>
    /// <param name="id">Id of the tab, or null for the active one.</param>
    /// <param name="cancellationToken">Token of the tool.</param>
    /// <exception cref="ToolException">The tab has no viewer of this type, or the viewer has failed.</exception>
    public async Task<(Tab Tab, T Viewer)> Find<T>(int? id, CancellationToken cancellationToken)
        where T : GLBaseControl
    {
        var tab = await app.OnUi(() => tabFinder.Find(id), cancellationToken).ConfigureAwait(false);
        await WaitForLoad(tab, cancellationToken).ConfigureAwait(false);

        var viewer = await app.OnUi(() => TabFinder.GetViewer(tab) as T ?? throw CreateMissingError(tab, typeof(T), isActive: id == null), cancellationToken).ConfigureAwait(false);
        return (tab, viewer);
    }

    /// <summary>Waits until a tab and its first viewer have loaded or failed.</summary>
    public Task WaitForLoad(Tab tab, CancellationToken cancellationToken)
    {
        return tabFinder.WaitForLoad(tab, () =>
        {
            // A viewer in an inner tab that never showed loads only now
            var viewerTab = (tab.View as InnerTabsView)?.ViewerTab;
            viewerTab?.Load();

            return viewerTab is { IsLoading: true } ? null : tab;
        }, cancellationToken);
    }

    private ToolException CreateMissingError(Tab tab, Type type, bool isActive)
    {
        var needs = type.Name switch
        {
            nameof(GLWorldViewer) => "has no map",
            nameof(GLSceneViewer) => "has no 3D scene",
            _ => "has no rendered view",
        };
        var errors = TabFinder.GetErrors(tab);
        var failure = errors.Count > 0 ? $" Opening it failed: {string.Join(" | ", errors)}" : string.Empty;
        var implicitTab = isActive ? " No 'tab' was given, so the tool used the active tab." : string.Empty;

        return new ToolException($"Tab {tabFinder.IdOf(tab)} '{tab.Title}' {needs}.{failure}{implicitTab}");
    }

    /// <summary>Selects a tab and the inner tab with its first viewer, and waits for a frame. The window can stay minimized.</summary>
    /// <returns>Size of the view in pixels, or empty when there is nothing to draw.</returns>
    public async Task<Size> Show(Tab tab, GLBaseControl viewer, CancellationToken cancellationToken)
    {
        var size = Size.Empty;

        await app.OnUi(() =>
        {
            Select(tab);
            return true;
        }, cancellationToken).ConfigureAwait(false);

        await UiCalls.LimitWait(token => controlFinder.WaitFor(() =>
        {
            tabFinder.RequireOpen(tab);
            size = GetShownSize(viewer);
            return tab;
        }, token), cancellationToken).ConfigureAwait(false);

        // The view of a failed viewer is gone, but the error says more
        ThrowIfFailed(viewer);
        return size;
    }

    /// <summary>Selects a tab as <see cref="Show"/>, for a tool that needs the picture.</summary>
    /// <exception cref="ToolException">There is nothing to draw.</exception>
    public async Task<Size> ShowPicture(Tab tab, GLBaseControl viewer, CancellationToken cancellationToken)
    {
        var size = await Show(tab, viewer, cancellationToken).ConfigureAwait(false);
        return size.IsEmpty ? throw new ToolException("The viewer has nothing to capture yet.") : size;
    }

    /// <summary>Restores a minimized window behind the others, and waits until its views show.</summary>
    public async Task RestoreWindow(CancellationToken cancellationToken)
    {
        app.RestoreWindow();
        var window = app.Windows[0].PlatformWindow;
        await UiCalls.LimitWait(token => controlFinder.WaitFor(() => window.IsMinimized ? null : window, token), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Gets the size of the shown picture in pixels, or empty when the view is hidden. Call on the UI thread.</summary>
    public Size GetShownSize(GLBaseControl viewer) => app.Windows[0].Content.DrawList.FindPlace(viewer.Pictures)?.Size ?? Size.Empty;

    private void Select(Tab tab)
    {
        tabFinder.RequireOpen(tab);

        if (tab != app.ActiveTab)
        {
            app.Pane.FindList(tab)!.Select(tab);
        }

        if (tab.View is InnerTabsView { ViewerTab: { } viewerTab } view && viewerTab != view.Selected)
        {
            view.Select(viewerTab);
        }
    }

    /// <summary>
    /// Runs work on the viewer thread between two frames, with the OpenGL context. The view can be hidden.
    /// A cancel, a closed tab or a failed viewer ends the wait at once. Work that has not started by then never runs.
    /// </summary>
    /// <param name="tab">Tab with the viewer.</param>
    /// <param name="viewer">Viewer that runs the work.</param>
    /// <param name="work">Function that returns the result.</param>
    /// <param name="cancellationToken">Token of the tool.</param>
    /// <exception cref="ToolException">The tab was closed, or the viewer has failed.</exception>
    public Task<T> Run<T>(Tab tab, GLBaseControl viewer, Func<T> work, CancellationToken cancellationToken)
        => Await(tab, viewer, viewer.Queue.Run(work, cancellationToken), cancellationToken);

    /// <summary>Runs work that waits for frames of a viewer. All of them together have <see cref="FrameTimeout"/>.</summary>
    /// <param name="tab">Tab with the viewer.</param>
    /// <param name="viewer">Viewer that draws the frames.</param>
    /// <param name="work">Method that gets the token which ends the wait, and stays on the viewer thread.</param>
    /// <param name="cancellationToken">Token of the tool.</param>
    /// <exception cref="ToolException">The frames took too long, the tab was closed, or the viewer has failed.</exception>
    public Task<T> RunFrames<T>(Tab tab, GLBaseControl viewer, Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken)
    {
        var error = string.Create(CultureInfo.InvariantCulture, $"The tab drew no frame within {FrameTimeout.TotalSeconds:F0}s.");

        return UiCalls.LimitWait(token =>
        {
            // Work that waits for a frame never continues once the queue is closed
            var running = viewer.Queue.Run(() => work(token), token).Unwrap();
            var limited = running.WaitAsync(token).WaitAsync(viewer.Queue.ClosingToken);

            return Await(tab, viewer, limited, token);
        }, cancellationToken, FrameTimeout, error);
    }

    /// <summary>Awaits work of a viewer, and throws the reason when the viewer ends first.</summary>
    private async Task<T> Await<T>(Tab tab, GLBaseControl viewer, Task<T> work, CancellationToken cancellationToken)
    {
        try
        {
            return await work.ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            ThrowIfFailed(viewer);

            // Otherwise only a closed tab or quick preview ends a viewer
            var isOpen = await app.OnUi(() => app.Pane.FindList(tab) != null, cancellationToken).ConfigureAwait(false);

            if (isOpen)
            {
                throw new ToolException("The quick preview with the viewer has closed during the call.");
            }

            throw tabFinder.CreateNotOpenError(tab);
        }
    }

    /// <summary>Throws the error that has ended a viewer, if there is one. Any thread can call this.</summary>
    public static void ThrowIfFailed(GLBaseControl viewer)
    {
        if (viewer.Error is { } error)
        {
            throw new ToolException($"Error while rendering: {ReportedErrors.Summarize(ErrorReport.FormatForAutomation(error))}");
        }
    }

    /// <summary>Draws a frame with a change that was already made, so a missing frame is no error.</summary>
    /// <param name="tab">Tab with the viewer.</param>
    /// <param name="viewer">Viewer with the change.</param>
    /// <param name="size">Size of the view from <see cref="Show"/>.</param>
    /// <param name="cancellationToken">Token of the tool.</param>
    public async Task Redraw(Tab tab, GLBaseControl viewer, Size size, CancellationToken cancellationToken)
    {
        if (size.IsEmpty)
        {
            return;
        }

        try
        {
            await RunFrames(tab, viewer, token => viewer.DrawFrames(1, size, token), cancellationToken).ConfigureAwait(false);
        }
        catch (ToolException)
        {
            // The tab shows the error, or is closed
        }
    }
}
#endif
