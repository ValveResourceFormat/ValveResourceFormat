using Source2Viewer.Drawing;
using Source2Viewer.Platform;
using Source2Viewer.UI.Controls;
using Source2Viewer.UI.Core;

namespace Source2Viewer.Main;

/// <summary>A window of the app with its content. Belongs to the UI thread.</summary>
internal sealed class AppWindow
{
    public PlatformWindow PlatformWindow { get; }

    /// <summary>What the window shows, by default the title bar with the viewers below it.</summary>
    public UiWindow Content { get; init; }

    /// <summary>Title bar in the last build of <see cref="Content"/>.</summary>
    public TitleBar TitleBar { get; private set; }

    /// <summary>Pictures of the viewers in this window, from left to right.</summary>
    public List<ViewerPictures> Pictures { get; } = [];

    public AppWindow(App app, PlatformWindow window)
    {
        PlatformWindow = window;
        Content = new UiWindow(BuildContent);
        window.FrameNeeded = app.UiQueue.Wake;
        window.CloseRequested = () =>
        {
            // Close must not run inside of Run, which would keep its error for whoever awaits it
            app.UiQueue.Post(_ => app.Close(), null);
            return app.UiQueue.Run(static () => true);
        };
    }

    /// <summary>Takes the newest pictures of the viewers, and builds the content when the last build is too old to be drawn again.</summary>
    /// <param name="time">Time of the frame.</param>
    /// <param name="hasRunCode">Whether any code has run on this thread since the last frame, which may have changed what shows.</param>
    /// <param name="isMinimized">Whether the window is minimized. Its viewers count as hidden then.</param>
    public void Update(TimeSpan time, bool hasRunCode, bool isMinimized)
    {
        foreach (var pictures in Pictures)
        {
            if (isMinimized)
            {
                pictures.Hide();
            }
            else
            {
                pictures.TakeNewest();
            }
        }

        if (hasRunCode || Content.NeedsBuild(PlatformWindow.Size, PlatformWindow.Scale, time))
        {
            Build(time);
        }
    }

    /// <summary>Builds the content for the current size and scale of the window.</summary>
    public void Build(TimeSpan time)
    {
        var size = PlatformWindow.Size;
        var scale = PlatformWindow.Scale;

        TitleBar = TitleBar.Create(size.Width, scale);
        Content.Build(size, scale, time);
    }

    private void BuildContent(Ui ui)
    {
        ui.TitleBar(TitleBar.Height, TitleBar.Minimize, TitleBar.Maximize, TitleBar.Close);

        using (ui.Row())
        {
            foreach (var pictures in Pictures)
            {
                using (ui.Item(pictures))
                {
                    ui.Viewport("Viewer", pictures);
                }
            }
        }
    }
}
