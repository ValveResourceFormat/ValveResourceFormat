using System.Collections.Concurrent;
using System.Drawing;
using System.Threading.Tasks;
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

    /// <summary>Callbacks for the next inputs of <see cref="InputKind.CloseRequested"/>, one for each.</summary>
    private readonly ConcurrentQueue<Action> CloseRequests = new();

    /// <summary>Last title passed to <see cref="IPlatform.SetWindowTitle"/>.</summary>
    private string SentTitle;

    /// <summary>Last badge passed to <see cref="IPlatform.SetTaskbarBadge"/>.</summary>
    private TaskbarBadge? SentBadge;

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

    /// <summary>Badge of the taskbar button, or null for none.</summary>
    public TaskbarBadge? Badge { get; set; }

    /// <summary>Whether the window is maximized, as of the last <see cref="Update"/>.</summary>
    public bool IsMaximized { get; private set; }

    /// <summary>Pictures of all viewers in this window, also of hidden ones.</summary>
    public List<ViewerPictures> Pictures { get; } = [];

    /// <param name="app">App that contains the window.</param>
    /// <param name="window">Native window, with the title of an empty window.</param>
    public AppWindow(Application app, PlatformWindow window)
    {
        App = app;
        Title = FormatTitle(null);
        SentTitle = Title;
        PlatformWindow = window;
        Content = new UiWindow(app.Fonts, ui => BuildContent?.Invoke(ui)) { UrgentJobs = app.ClosingJobs };
        window.FrameNeeded = app.UiQueue.Wake;
        window.CloseRequested = () =>
        {
            AddCloseRequest(Close);

            // The main thread waits for the task, which must end without a thread of the pool
            var isResponding = new TaskCompletionSource();
            app.UiQueue.Post(isResponding.SetResult);

            return Task.WhenAny(isResponding.Task, app.UiQueue.Closed);
        };
        window.SessionEnding = () =>
        {
            var answer = new TaskCompletionSource<Task<bool>>();
            AddCloseRequest(() => answer.SetResult(app.Closing.PrepareSessionEndAsync()));

            return answer.Task.Unwrap();
        };
        window.SessionEnded = () => app.UiQueue.Post(app.Closing.Close);
    }

    /// <summary>Queues a request of the main thread to close the app, behind the input that the user has made before.</summary>
    /// <param name="request">Callback for the UI thread.</param>
    private void AddCloseRequest(Action request)
    {
        CloseRequests.Enqueue(request);
        PlatformWindow.AddInput(new InputEvent { Kind = InputKind.CloseRequested });
    }

    /// <summary>Cancels the open dialog, or closes the app without one. A dialog that waits for the closing of the app doesn't count.</summary>
    private void Close()
    {
        if (Content.TopDialog is { IsBlocked: false } dialog)
        {
            dialog.Cancel();
        }
        else
        {
            App.Closing.RequestClose();
        }
    }

    /// <summary>Gets the title for a window.</summary>
    /// <param name="path">Path or name of the content, or null for none.</param>
    public static string FormatTitle(string? path)
    {
        var title = path == null ? AppInfo.Name : $"{AppInfo.Name} - {path}";

        return Automation.WindowTitlePrefix + title;
    }

    /// <summary>Gets the title for the bottom panel, without the name of the app.</summary>
    /// <inheritdoc cref="FormatTitle"/>
    public static string FormatPanelTitle(string? path) => Automation.WindowTitlePrefix + path;

    /// <summary>
    /// Takes the newest pictures of the viewers, handles the input, and builds outdated content again. An input, or work posted meanwhile, can close the app.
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
        var runsTransitions = Settings.Config.SmoothTransitions ?? inputSettings.RunsTransitions;

        // A minimized window gets no frames for the end of a transition, which keeps a closed tab until then
        inputSettings = inputSettings with { RunsTransitions = runsTransitions && !isMinimized };

        if (Content.InputSettings != inputSettings)
        {
            // An endless motion requests its next frame only in a build with transitions
            Content.InputSettings = inputSettings;
            Content.SetOutdated();
        }

        Content.CanPaste = App.Platform.HasClipboardText;
        PlatformWindow.TakeInputs(Inputs);

        foreach (var input in Inputs)
        {
            bool isHandled;

            do
            {
                // Before each input, which can be for a page that the posted work opens
                RunPosted();

                if (App.Closing.IsClosed)
                {
                    return;
                }

                isHandled = HandleInput(input, time);
            }
            while (!isHandled);

            if (input.Kind == InputKind.CloseRequested && CloseRequests.TryDequeue(out var request))
            {
                request();
                Content.SetOutdated();
            }
        }

        RunPosted();

        if (App.Closing.IsClosed)
        {
            return;
        }

        if (Inputs.Count > 0 || Content.NeedsBuild(PlatformWindow.Size, PlatformWindow.Scale, time))
        {
            Build(time);
        }

        // An input can refer to a control of a closed tab
        Inputs.Clear();
        UpdatePlatform();

        foreach (var pictures in Pictures)
        {
            if (Content.DrawList.FindPlace(pictures) == null)
            {
                pictures.Hide();
            }
        }
    }

    /// <summary>Passes an input to the content. An error stops only the action of that input.</summary>
    /// <inheritdoc cref="UiWindow.HandleInput"/>
    private bool HandleInput(in InputEvent input, TimeSpan time)
    {
        try
        {
            return Content.HandleInput(input, time);
        }
        catch (Exception e)
        {
            ErrorReport.ShowError(App, e);
            return true;
        }
    }

    /// <summary>Runs the work that was posted since the last call, such as the start of a job.</summary>
    private void RunPosted()
    {
        if (App.RunPosted())
        {
            Content.SetOutdated();
        }
    }

    /// <summary>Sends a changed title, badge, pointer and caret to the platform, and then copies and pastes text.</summary>
    private void UpdatePlatform()
    {
        if (Title != SentTitle)
        {
            SentTitle = Title;
            App.Platform.SetWindowTitle(PlatformWindow, Title);
        }

        if (Badge != SentBadge)
        {
            SentBadge = Badge;
            App.Platform.SetTaskbarBadge(PlatformWindow, Badge);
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
            // Before the job begins, because a paste of the same frame needs the text
            var copying = App.Platform.SetClipboardText(text);
            App.Jobs.Start("Copy text", job => job.Wait(copying));
        }

        while (Content.TakeRequestedPaste() is { } paste)
        {
            App.Platform.PasteText(PlatformWindow, paste);
        }
    }

    /// <summary>Starts a viewer whose pictures show in the window, and deletes the pictures after the end of the viewer.</summary>
    /// <returns>Task that ends when the viewer and all pictures are freed.</returns>
    public async Task RunViewerAsync(GLBaseControl viewer)
    {
        App.Viewers.Add(viewer);
        Pictures.Add(viewer.Pictures);
        viewer.Start();

        await viewer.Ended;

        App.Viewers.Remove(viewer);
        Pictures.Remove(viewer.Pictures);
        viewer.Pictures.Delete();
    }

    /// <summary>Builds the content for the current size and scale of the window.</summary>
    public void Build(TimeSpan time) => Content.Build(PlatformWindow.Size, PlatformWindow.Scale, time);
}
