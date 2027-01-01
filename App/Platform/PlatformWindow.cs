using System.Diagnostics;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.App.Platform;

/// <summary>Native window. The main thread writes the state, and the UI thread reads the state and draws.</summary>
/// <param name="handle">Pointer to the SDL window.</param>
/// <param name="context">Pointer to the OpenGL context of the window.</param>
internal sealed class PlatformWindow(nint handle, nint context) : IDisposable
{
    /// <summary>Position outside of the content, for a pointer that is on no control.</summary>
    public static readonly Point Outside = new(-1, -1);

    private readonly Lock StateLock = new();
    private long RefreshTicks;

    /// <summary>Inputs that the UI thread has not taken yet, oldest first.</summary>
    private readonly List<InputEvent> Inputs = [];

    /// <summary>Title bar of the last presented frame, or without any part before the first one. Guarded by <see cref="StateLock"/>.</summary>
    private readonly TitleBar TitleBar = new();

    public nint Handle { get; } = handle;

    public nint Context { get; } = context;

    /// <summary>HWND of the window, or 0 on systems other than Windows.</summary>
    public nint SystemHandle { get; init; }

    /// <summary>Callback for when the window needs a new frame, called on the main thread.</summary>
    public Action? FrameNeeded { get; set; }

    /// <summary>
    /// Callback for when the user closes the window, called on the main thread. The window stays open until hidden.
    /// The task ends when the UI thread responds, which handles the earlier input first, or when the UI thread ends.
    /// </summary>
    public Func<Task>? CloseRequested { get; set; }

    /// <summary>
    /// Callback for when the system asks whether the session may end, called on the main thread.
    /// The task returns whether the app agrees, and may never end when the UI thread ends meanwhile.
    /// </summary>
    public Func<Task<bool>>? SessionEnding { get; set; }

    /// <summary>Callback for when the session ends, called on the main thread. The system may end the process at once.</summary>
    public Action? SessionEnded { get; set; }

    /// <summary>Callback for when the desktop ends fullscreen without a request of the app, called on the main thread. Windows never does that.</summary>
    public Action? FullscreenEnded { get; set; }

    /// <summary>
    /// Callback for when files or a text are dragged onto the window, called on the main thread. Only on Windows.
    /// The task returns whether a drop would open a file, and may never end.
    /// </summary>
    public Func<DraggedPaths, Task<bool>>? DragEntered { get; set; }

    /// <summary>Callback for when files or a text are dropped on the window, called on the main thread.</summary>
    public Action<DraggedPaths>? Dropped { get; set; }

    /// <summary>Callback for when a frame with another title bar was presented, called on the UI thread.</summary>
    public Action? TitleBarChanged { get; set; }

    /// <summary>
    /// Whether the system handles the mouse at a point in pixels of the content, called on the main thread.
    /// Null for a window without edges that lie over the title bar.
    /// </summary>
    public Func<Point, bool>? IsFrame { get; set; }

    /// <summary>Finds <see cref="InputEvent.ScreenEdge"/> for a point in pixels of the content, called on the main thread. Null for a window without a known place on a display.</summary>
    public Func<Point, Point>? FindScreenEdge { get; init; }

    /// <summary>Event that <see cref="RequestFrame"/> resets until a frame of the current size was presented.</summary>
    public ManualResetEvent FramePresented { get; } = new(true);

    /// <summary><see cref="Stopwatch"/> timestamp of the first of several frames in a row with an outdated size, or null. UI thread only.</summary>
    public long? OutdatedSince { get; set; }

    /// <summary>Size of the content in pixels.</summary>
    public Size Size
    {
        get
        {
            lock (StateLock)
            {
                return field;
            }
        }
        private set;
    }

    /// <summary>Value of <see cref="WantsFullscreen"/> at the last <see cref="RequestFrame"/>. On Linux, <see cref="Size"/> can still be the one of fullscreen when this becomes false.</summary>
    public bool HasFullscreenSize
    {
        get
        {
            lock (StateLock)
            {
                return field;
            }
        }
        private set;
    }

    /// <summary>Scale of the display that the window is on, 1 for 100%.</summary>
    public float Scale
    {
        get
        {
            lock (StateLock)
            {
                return field;
            }
        }
        private set;
    } = 1;

    /// <summary>Pixels for each unit of SDL, which can be more than one on Wayland. Main thread only.</summary>
    public float PixelDensity { get; set; } = 1;

    /// <inheritdoc cref="TitleBar.IsMenuOpen"/>
    public bool IsMenuOpen
    {
        get
        {
            lock (StateLock)
            {
                return TitleBar.IsMenuOpen;
            }
        }
    }

    /// <inheritdoc cref="TitleBar.IsMenuActive"/>
    public bool IsMenuActive
    {
        get
        {
            lock (StateLock)
            {
                return TitleBar.IsMenuActive;
            }
        }
    }

    /// <inheritdoc cref="TitleBar.SmallestWidth"/>
    public float SmallestWidth
    {
        get
        {
            lock (StateLock)
            {
                return TitleBar.SmallestWidth;
            }
        }
    }

    /// <summary>Time between two refreshes of the display that the window is on.</summary>
    public TimeSpan RefreshInterval
    {
        get => TimeSpan.FromTicks(Volatile.Read(ref RefreshTicks));
        set => Volatile.Write(ref RefreshTicks, value.Ticks);
    }

    /// <summary>Whether the window is minimized, or completely covered where the system tells that.</summary>
    public bool IsMinimized
    {
        get => Volatile.Read(ref field);
        set => Volatile.Write(ref field, value);
    }

    /// <summary>Whether the window is maximized, or was before being minimized.</summary>
    public bool IsMaximized
    {
        get => Volatile.Read(ref field);
        set => Volatile.Write(ref field, value);
    }

    /// <summary>Whether the app has asked for fullscreen, also before the window has changed. Main thread only.</summary>
    public bool WantsFullscreen { get; set; }

    /// <summary>Whether the pointer is on a button or free part of the title bar. Moves from SDL are ignored meanwhile. Main thread only.</summary>
    public bool IsPointerOnTitleBar { get; set; }

    /// <summary>Place where the pointer shows again, in pixels of the content, while the window hides and holds the pointer. Null otherwise. Main thread only.</summary>
    public Point? HeldPointer { get; set; }

    /// <summary>Whether Alt+Space goes to the content instead of opening the system menu.</summary>
    public bool KeepsSystemKeys
    {
        get => Volatile.Read(ref field);
        set => Volatile.Write(ref field, value);
    }

    /// <summary>Whether the right Alt key of the keyboard layout is AltGr, known since the last press. Main thread only.</summary>
    public bool HasAltGr { get; set; }

    /// <summary>Finds the part of the title bar at a point in pixels of the content, in the last presented frame.</summary>
    public TitleBarPart FindInTitleBar(Point point)
    {
        lock (StateLock)
        {
            return TitleBar.Find(point);
        }
    }

    /// <summary>Sets the size and scale, and requests a new frame. Main thread only.</summary>
    public void RequestFrame(Size newSize, float newScale)
    {
        lock (StateLock)
        {
            Size = newSize;
            Scale = newScale;
            HasFullscreenSize = WantsFullscreen;
            FramePresented.Reset();
        }

        FrameNeeded?.Invoke();
    }

    /// <summary>Queues an input for the UI thread, and requests a new frame. A move replaces the move right before, and adds that distance.</summary>
    public void AddInput(in InputEvent input)
    {
        lock (StateLock)
        {
            if (input.Kind == InputKind.PointerMoved && Inputs.Count > 0 && Inputs[^1].Kind == InputKind.PointerMoved)
            {
                Inputs[^1] = input with { Distance = Inputs[^1].Distance + input.Distance };
            }
            else
            {
                Inputs.Add(input);
            }
        }

        FrameNeeded?.Invoke();
    }

    /// <summary>Replaces the content of a list with the queued inputs, and empties the queue.</summary>
    public void TakeInputs(List<InputEvent> inputs)
    {
        lock (StateLock)
        {
            inputs.Clear();
            inputs.AddRange(Inputs);
            Inputs.Clear();
        }
    }

    /// <summary>Stores the title bar of a presented frame, and sets <see cref="FramePresented"/> if the size is current. UI thread only.</summary>
    public void OnPresented(Size presentedSize, TitleBar presentedTitleBar)
    {
        bool hasChanged;

        lock (StateLock)
        {
            hasChanged = TitleBar.CopyFrom(presentedTitleBar);

            if (presentedSize == Size)
            {
                FramePresented.Set();
            }
        }

        if (hasChanged)
        {
            TitleBarChanged?.Invoke();
        }
    }

    public void Dispose() => FramePresented.Dispose();
}
