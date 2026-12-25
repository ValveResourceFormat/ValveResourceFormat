#if DEBUG
using System.Threading.Tasks;
using Source2Viewer.Configuration;
using Source2Viewer.Drawing;
using Source2Viewer.Files;
using Source2Viewer.UI.Base;
using ValveResourceFormat.IO;
using ValveResourceFormat.Renderer;

namespace Source2Viewer.Main;

/// <summary>Shows a <see cref="ColorViewer"/> in a window, beside those that it has already. Belongs to the UI thread.</summary>
internal sealed class ColorView
{
    private readonly App App;
    private readonly AppWindow Window;

    public ColorViewer Viewer { get; }

    /// <summary>Task that ends when nothing of the view is left.</summary>
    private readonly Task Ended;

    private ColorView(App app, AppWindow window, float firstHue)
    {
        App = app;
        Window = window;

        var fileLoader = new GameFileLoader(null, null);
        var rendererContext = new RendererContext(fileLoader, new GuiLoggerAdapter(nameof(RendererContext)));
        Viewer = new ColorViewer(app.Platform, rendererContext, app.UiQueue, firstHue);
        Ended = ShowAsync(fileLoader);
    }

    /// <summary>Opens a view with a new viewer.</summary>
    /// <param name="app">The app, which waits for the viewer when it closes.</param>
    /// <param name="window">The window that shows the pictures.</param>
    /// <param name="firstHue">Place of the first color in the color circle, from 0 to 1.</param>
    public static ColorView Open(App app, AppWindow window, float firstHue = 0)
        => new(app, window, firstHue);

    private async Task ShowAsync(GameFileLoader fileLoader)
    {
        App.Viewers.Add(Viewer);
        Window.Pictures.Add(Viewer.Pictures);
        Viewer.Start();

        await Viewer.Ended;

        App.Viewers.Remove(Viewer);
        Window.Pictures.Remove(Viewer.Pictures);
        Viewer.Pictures.Delete();
        fileLoader.Dispose();

        if (Viewer.Error != null)
        {
            // Show no box, because boxes are for errors that end the app
            Log.Error(nameof(ColorView), $"The viewer failed: {Viewer.Error}");
            Automation.TryReportError(Viewer.Error.ToString());
        }
    }

    /// <summary>Takes the view out of the window at once.</summary>
    /// <returns>A task that ends when nothing of the view is left.</returns>
    public Task CloseAsync()
    {
        Window.Pictures.Remove(Viewer.Pictures);
        Viewer.CloseAsync();
        return Ended;
    }
}
#endif
