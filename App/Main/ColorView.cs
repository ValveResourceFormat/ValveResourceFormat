#if DEBUG
using System.Threading.Tasks;
using ValveResourceFormat.App.Configuration;
using ValveResourceFormat.App.Drawing;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.IO;
using ValveResourceFormat.Renderer;
using ValveResourceFormat.UI.Base;

namespace ValveResourceFormat.App.Main;

/// <summary>View with a <see cref="ColorViewer"/>, to the right of the other viewers in a window. UI thread only.</summary>
internal sealed class ColorView
{
    private readonly Application App;
    private readonly AppWindow Window;

    public ColorViewer Viewer { get; }

    /// <summary>Task that ends when the viewer and all pictures are freed.</summary>
    private readonly Task Ended;

    private ColorView(Application app, AppWindow window, float firstHue)
    {
        App = app;
        Window = window;

        var fileLoader = new GameFileLoader(null, null);
        var rendererContext = new RendererContext(fileLoader, new GuiLoggerAdapter(nameof(RendererContext)));
        Viewer = new ColorViewer(app.Platform, rendererContext, app.UiQueue, firstHue);
        Ended = ShowAsync(fileLoader);
    }

    /// <summary>Opens a view with a new viewer.</summary>
    /// <param name="app">App that waits for the viewer when closing.</param>
    /// <param name="window">Window that shows the pictures.</param>
    /// <param name="firstHue">Hue of the first frame, from 0 to 1.</param>
    public static ColorView Open(Application app, AppWindow window, float firstHue = 0)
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

    /// <summary>Removes the view from the window at once, and ends the viewer.</summary>
    /// <returns>Task that ends when the viewer and all pictures are freed.</returns>
    public Task CloseAsync()
    {
        Window.Pictures.Remove(Viewer.Pictures);
        Viewer.CloseAsync();
        return Ended;
    }
}
#endif
