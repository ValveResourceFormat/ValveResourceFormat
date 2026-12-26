using Source2Viewer.Drawing;
using Source2Viewer.Platform;
using Source2Viewer.UI.Controls;
using Source2Viewer.UI.Core;

namespace Source2Viewer.Main;

/// <summary>Window of the app with title bar, page and viewers, owned by the UI thread.</summary>
internal sealed class AppWindow
{
    public PlatformWindow PlatformWindow { get; }

    /// <summary>Content of the window, by default the title bar above the page and the viewers.</summary>
    public UiWindow Content { get; init; }

    /// <summary>Title bar in the last build of <see cref="Content"/>.</summary>
    public TitleBar TitleBar { get; private set; }

    /// <summary>Callback that builds the page to the left of the viewers, or null for none.</summary>
    public Action<Ui>? BuildPage { get; set; }

    /// <summary>Pictures of the viewers in this window, from left to right.</summary>
    public List<ViewerPictures> Pictures { get; } = [];

    public AppWindow(App app, PlatformWindow window)
    {
        PlatformWindow = window;
        Content = new UiWindow(app.Fonts, BuildContent);
        window.FrameNeeded = app.UiQueue.Wake;
        window.CloseRequested = () =>
        {
            // Don't call Close inside of Run, which would move an error into the returned task
            app.UiQueue.Post(_ => app.Close(), null);
            return app.UiQueue.Run(static () => true);
        };
    }

    /// <summary>Takes the newest pictures of the viewers, and builds outdated content again.</summary>
    /// <param name="time">Time of the frame.</param>
    /// <param name="hasRunCode">Whether any code ran on the UI thread since the last frame, which may have changed the content.</param>
    /// <param name="isMinimized">Whether the window is minimized, which hides the viewers.</param>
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
            BuildPage?.Invoke(ui);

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
