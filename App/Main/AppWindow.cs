using System.Drawing;
using Source2Viewer.Drawing;
using Source2Viewer.Platform;
using Source2Viewer.UI.Controls;
using Source2Viewer.UI.Core;

namespace Source2Viewer.Main;

/// <summary>Window of the app with title bar, page and viewers, owned by the UI thread.</summary>
internal sealed class AppWindow
{
    private readonly App App;

    /// <summary>Inputs of the current frame, in a list that every frame uses again.</summary>
    private readonly List<InputEvent> Inputs = [];

    /// <summary>Last shape passed to <see cref="IPlatform.SetPointerShape"/>.</summary>
    private PointerShape PointerShape;

    /// <summary>Last place passed to <see cref="IPlatform.SetTextInput"/>.</summary>
    private Rectangle? CaretPlace;

    public PlatformWindow PlatformWindow { get; }

    /// <summary>Title bar above the page and the viewers.</summary>
    public UiWindow Content { get; }

    /// <summary>Title bar in the last build of <see cref="Content"/>.</summary>
    public TitleBar TitleBar { get; private set; }

    /// <summary>Callback that builds the page to the left of the viewers, or null for none.</summary>
    public Action<Ui>? BuildPage { get; set; }

    /// <summary>Pictures of the viewers in this window, from left to right.</summary>
    public List<ViewerPictures> Pictures { get; } = [];

    public AppWindow(App app, PlatformWindow window)
    {
        App = app;
        PlatformWindow = window;
        Content = new UiWindow(app.Fonts, BuildContent, () => app.UiQueue.RunPending());
        window.FrameNeeded = app.UiQueue.Wake;
        window.CloseRequested = () =>
        {
            // Don't call Close inside of Run, which would move an error into the returned task
            app.UiQueue.Post(_ => app.Close(), null);
            return app.UiQueue.Run(static () => true);
        };
    }

    /// <summary>
    /// Takes the newest pictures of the viewers, handles the input, and builds outdated content again.
    /// Then sends the changes to the platform, and deletes the pictures of hidden viewers. An input can close the app.
    /// </summary>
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

        if (hasRunCode)
        {
            Content.SetOutdated();
        }

        Content.InputSettings = App.Platform.InputSettings;
        PlatformWindow.TakeInputs(Inputs);

        foreach (var input in Inputs)
        {
            Content.HandleInput(input, time);

            if (App.IsClosed)
            {
                return;
            }
        }

        if (hasRunCode || Inputs.Count > 0 || Content.NeedsBuild(PlatformWindow.Size, PlatformWindow.Scale, time))
        {
            Build(time);
        }

        UpdatePlatform();

        foreach (var pictures in Pictures)
        {
            if (!IsPainted(pictures))
            {
                pictures.Hide();
            }
        }
    }

    /// <summary>Sends the pointer, the caret and copied text to the platform when they changed.</summary>
    private void UpdatePlatform()
    {
        if (Content.PointerShape != PointerShape)
        {
            PointerShape = Content.PointerShape;
            App.Platform.SetPointerShape(PointerShape);
        }

        if (Content.TakeEndedComposition())
        {
            App.Platform.ClearComposition(PlatformWindow);
        }

        if (Content.CaretPlace != CaretPlace)
        {
            CaretPlace = Content.CaretPlace;
            App.Platform.SetTextInput(PlatformWindow, CaretPlace);
        }

        if (Content.TakeCopiedText() is { } text)
        {
            App.Platform.SetClipboardText(text);
        }
    }

    /// <summary>Whether the last build has painted the viewer, which needs a visible place in the window.</summary>
    private bool IsPainted(ViewerPictures pictures)
    {
        foreach (var place in Content.DrawList.Viewports)
        {
            if (place.Viewport == pictures)
            {
                return true;
            }
        }

        return false;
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
