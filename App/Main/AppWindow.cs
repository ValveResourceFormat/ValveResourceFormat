using Source2Viewer.Drawing;
using Source2Viewer.Platform;

namespace Source2Viewer.Main;

/// <summary>A window of the app. Belongs to the UI thread.</summary>
internal sealed class AppWindow
{
    public PlatformWindow PlatformWindow { get; }

    /// <summary>Pictures of the viewers in this window, from left to right.</summary>
    public List<ViewerPictures> Pictures { get; } = [];

    public AppWindow(App app, PlatformWindow window)
    {
        PlatformWindow = window;
        window.FrameNeeded = app.UiQueue.Wake;
        window.CloseRequested = () =>
        {
            // Close must not run inside of Run, which would keep its error for whoever awaits it
            app.UiQueue.Post(_ => app.Close(), null);
            return app.UiQueue.Run(static () => true);
        };
    }
}
