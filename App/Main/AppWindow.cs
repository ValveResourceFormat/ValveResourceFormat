using System.Drawing;
using ValveResourceFormat.App.Configuration;
using ValveResourceFormat.App.Drawing;
using ValveResourceFormat.App.Platform;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.Main;

/// <summary>Window of the app, owned by the UI thread.</summary>
internal sealed class AppWindow
{
    private readonly Application App;

    /// <summary>Inputs of the current frame, in a list that every frame uses again.</summary>
    private readonly List<InputEvent> Inputs = [];

    /// <summary>Last title passed to <see cref="IPlatform.SetWindowTitle"/>.</summary>
    private string SentTitle;

    /// <summary>Last shape passed to <see cref="IPlatform.SetPointerShape"/>.</summary>
    private PointerShape PointerShape;

    /// <summary>Last place passed to <see cref="IPlatform.SetTextInput"/>.</summary>
    private Rectangle? CaretPlace;

    public PlatformWindow PlatformWindow { get; }

    public UiWindow Content { get; }

    /// <summary>Callback that builds the content of the window, or null for none.</summary>
    public Action<Ui>? BuildContent { get; set; }

    /// <summary>Title of the window and the taskbar button, from <see cref="FormatTitle"/>.</summary>
    public string Title { get; set; }

    /// <summary>Whether the window is maximized, as of the last <see cref="Update"/>.</summary>
    public bool IsMaximized { get; private set; }

    /// <summary>Pictures of the viewers in this window, from left to right.</summary>
    public List<ViewerPictures> Pictures { get; } = [];

    /// <param name="app">App that contains the window.</param>
    /// <param name="window">Native window, with the title of an empty window.</param>
    public AppWindow(Application app, PlatformWindow window)
    {
        App = app;
        Title = FormatTitle(null);
        SentTitle = Title;
        PlatformWindow = window;
        Content = new UiWindow(app.Fonts, ui => BuildContent?.Invoke(ui), () => app.UiQueue.RunPending());
        window.FrameNeeded = app.UiQueue.Wake;
        window.CloseRequested = () =>
        {
            // Don't call Close inside of Run, which would move an error into the returned task
            app.UiQueue.Post(_ => app.Close(), null);
            return app.UiQueue.Run(static () => true);
        };
    }

    /// <summary>Gets the title for a window.</summary>
    /// <param name="path">Path or name of the content, or null for none.</param>
    public static string FormatTitle(string? path)
    {
        var title = path == null ? "Source 2 Viewer" : $"Source 2 Viewer - {path}";

        return Automation.WindowTitlePrefix + title;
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

        if (hasRunCode || IsMaximized != PlatformWindow.IsMaximized)
        {
            IsMaximized = PlatformWindow.IsMaximized;
            Content.SetOutdated();
        }

        var inputSettings = App.Platform.InputSettings;

        Content.InputSettings = inputSettings with { RunsTransitions = Settings.Config.SmoothTransitions ?? inputSettings.RunsTransitions };
        Content.CanPaste = App.Platform.HasClipboardText;
        PlatformWindow.TakeInputs(Inputs);

        foreach (var input in Inputs)
        {
            Content.HandleInput(input, time);

            if (App.IsClosed)
            {
                return;
            }
        }

        if (Inputs.Count > 0 || Content.NeedsBuild(PlatformWindow.Size, PlatformWindow.Scale, time))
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

    /// <summary>Sends the title, the pointer and the caret to the platform when they changed, and then copies and pastes text.</summary>
    private void UpdatePlatform()
    {
        if (Title != SentTitle)
        {
            SentTitle = Title;
            App.Platform.SetWindowTitle(PlatformWindow, Title);
        }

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

        if (Content.TakeRequestedPaste())
        {
            App.Platform.PasteText(PlatformWindow);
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
    public void Build(TimeSpan time) => Content.Build(PlatformWindow.Size, PlatformWindow.Scale, time);
}
