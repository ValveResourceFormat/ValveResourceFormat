using Source2Viewer.Platform;

namespace Source2Viewer.Main;

/// <summary>A window of the app. Belongs to the UI thread.</summary>
internal sealed class AppWindow
{
    public PlatformWindow PlatformWindow { get; }

    public AppWindow(App app, PlatformWindow window)
    {
        PlatformWindow = window;
        window.FrameNeeded = app.UiQueue.Wake;
        window.CloseRequested = () => app.UiQueue.Post(_ => app.Close(), null);
    }
}
