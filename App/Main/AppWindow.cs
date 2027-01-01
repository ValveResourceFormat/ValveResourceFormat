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

    /// <summary>Last state passed to <see cref="IPlatform.SetFullscreen"/>.</summary>
    private bool SentFullscreen;

    /// <summary>Last shape passed to <see cref="IPlatform.SetPointerShape"/>.</summary>
    private PointerShape PointerShape;

    /// <summary>Last place passed to <see cref="IPlatform.HoldPointer"/>.</summary>
    private Point? HeldPointer;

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

    /// <summary>View that fills the window and the display, or null outside of fullscreen.</summary>
    public View? FullscreenView { get; set; }

    /// <summary>Value of <see cref="PlatformWindow.HasFullscreenSize"/> as of the last <see cref="Update"/>. False while minimized, when the window can't change its size.</summary>
    private bool HasFullscreenSize;

    /// <summary>
    /// Whether the window builds only the selected view, until the window has its usual size again.
    /// A build of everything in the size of the display would cut the scroll positions.
    /// </summary>
    public bool IsFullscreen => FullscreenView != null || HasFullscreenSize;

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
        Content = new UiWindow(app.Fonts, ui => BuildContent?.Invoke(ui))
        {
            UrgentJobs = app.ClosingJobs,

            // No input tells about a window that opens behind others
            IsActive = false,
        };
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
        window.FullscreenEnded = () => app.UiQueue.Post(() => FullscreenView = null);

        var droppedFiles = new DroppedFiles(app, this);
        window.DragEntered = dragged => app.UiQueue.Run(() => droppedFiles.CanOpenAsync(dragged)).Unwrap();
        window.Dropped = dropped => app.UiQueue.Post(() => droppedFiles.Open(dropped));
    }

    /// <summary>Queues a request of the main thread to close the app, behind the input that the user has made before.</summary>
    /// <param name="request">Callback for the UI thread.</param>
    private void AddCloseRequest(Action request)
    {
        CloseRequests.Enqueue(request);
        PlatformWindow.AddInput(new InputEvent { Kind = InputKind.CloseRequested });
    }

    /// <summary>
    /// Cancels the open dialog, or closes the app without one. A popover closes with the app. A dialog that waits for the closing of the app doesn't count.
    /// A question of the closing stays, or a double click on the button would open and cancel it.
    /// </summary>
    private void Close()
    {
        if (Content.TopDialog is { IsBlocked: false } dialog && !App.Closing.IsAsking)
        {
            dialog.Cancel();

            if (dialog.KeepsWindowOpen)
            {
                return;
            }
        }

        App.Closing.RequestClose();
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
            pictures.HasVerticalSync = Settings.Vsync.Value;

            if (!isMinimized)
            {
                pictures.TakeNewest();
            }
        }

        var hasFullscreenSize = PlatformWindow.HasFullscreenSize && !isMinimized;

        if (hasRunCode || IsMaximized != PlatformWindow.IsMaximized || HasFullscreenSize != hasFullscreenSize)
        {
            IsMaximized = PlatformWindow.IsMaximized;
            HasFullscreenSize = hasFullscreenSize;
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

        if (Content.NextRepeat <= time)
        {
            // Last, because the button can be released in the same frame
            Inputs.Add(new InputEvent { Kind = InputKind.ButtonRepeated, Time = time });
        }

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

            if (input.Kind == InputKind.WindowDeactivated && HeldPointer != null)
            {
                // The platform has let go of the pointer, and a later input of the frame can hold it again
                HeldPointer = null;
                App.Platform.HoldPointer(PlatformWindow, null);
            }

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
            var isShown = !isMinimized && Content.DrawList.FindPlace(pictures) != null;

            if (!isShown)
            {
                pictures.Hide();
            }

            var isRunning = isShown && Content.IsActive;
            pictures.SetRunning(isRunning, isHeard: isRunning && Content.HasFocusAround(pictures));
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

    /// <summary>Sends a changed title, badge, pointer, caret and fullscreen to the platform, and then copies and pastes text.</summary>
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

        if (Content.HeldPointer != HeldPointer)
        {
            HeldPointer = Content.HeldPointer;
            App.Platform.HoldPointer(PlatformWindow, HeldPointer);
        }

        var isFullscreen = FullscreenView != null;

        // After HoldPointer, whose place belongs to the old window. A minimized window changes once it is restored.
        if (isFullscreen != SentFullscreen && !PlatformWindow.IsMinimized)
        {
            SentFullscreen = isFullscreen;
            App.Platform.SetFullscreen(PlatformWindow, isFullscreen);
        }

        PlatformWindow.KeepsSystemKeys = Content.KeepsSystemKeys || isFullscreen;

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

            // The error of another job would wait behind the dialog
            var jobs = Content.TopDialog?.Jobs ?? App.Jobs;
            jobs.Start("Copy text", job => job.Wait(copying));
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
#if DEBUG
        viewer.Clock = App.Clock;
#endif
        viewer.Start();

        await viewer.Ended;

        App.Viewers.Remove(viewer);
        Pictures.Remove(viewer.Pictures);
        viewer.Pictures.Delete();
    }

    /// <summary>Builds the content for the current size and scale of the window.</summary>
    public void Build(TimeSpan time) => Content.Build(PlatformWindow.Size, PlatformWindow.Scale, time, isUrgent: !App.FirstFrame.IsCompleted);
}
