#if DEBUG
using System.Threading.Tasks;
using ValveResourceFormat.App.Drawing;

namespace ValveResourceFormat.App.Main;

/// <summary>View with a <see cref="ColorViewer"/>, to the right of the other ones in the gallery. UI thread only.</summary>
internal sealed class ColorView
{
    /// <summary>Open views, from left to right.</summary>
    public static List<ColorView> All { get; } = [];

    public ColorViewer Viewer { get; }

    /// <summary>Task that ends when the viewer and all pictures are freed.</summary>
    private readonly Task Ended;

    private ColorView(Application app, AppWindow window, float firstHue)
    {
        Viewer = new ColorViewer(app.Platform, app.UiQueue, firstHue)
        {
            FailedWork = new Progress<Exception>(error => ErrorReport.ShowError(app, error)),
        };
        Ended = ShowAsync(window);
    }

    /// <summary>Opens a view with a new viewer.</summary>
    /// <param name="app">App that waits for the viewer when closing.</param>
    /// <param name="window">Window that shows the pictures.</param>
    /// <param name="firstHue">Hue of the first frame, from 0 to 1.</param>
    public static ColorView Open(Application app, AppWindow window, float firstHue = 0)
        => new(app, window, firstHue);

    private async Task ShowAsync(AppWindow window)
    {
        All.Add(this);
        await window.RunViewerAsync(Viewer);
        All.Remove(this);
    }

    /// <summary>Removes the view from the gallery at once, and ends the viewer.</summary>
    /// <returns>Task that ends when the viewer and all pictures are freed.</returns>
    public Task CloseAsync()
    {
        All.Remove(this);
        _ = Viewer.CloseAsync();
        return Ended;
    }
}
#endif
