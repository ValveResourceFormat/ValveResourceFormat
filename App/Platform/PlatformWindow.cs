using System.Drawing;
using System.Threading;
using System.Threading.Tasks;

namespace Source2Viewer.Platform;

/// <summary>Native window. The main thread writes the state, and the UI thread reads the state and draws.</summary>
/// <param name="handle">Pointer to the SDL window.</param>
/// <param name="context">Pointer to the OpenGL context of the window.</param>
internal sealed class PlatformWindow(nint handle, nint context) : IDisposable
{
    private readonly Lock StateLock = new();
    private Size size;
    private float scale = 1;
    private TitleBar titleBar;
    private TimeSpan refreshInterval;
    private volatile bool isMinimized;

    public nint Handle { get; } = handle;

    public nint Context { get; } = context;

    /// <summary>Called on the main thread when the window needs a new frame.</summary>
    public Action? FrameNeeded { get; set; }

    /// <summary>
    /// Called on the main thread when the user closes the window, which stays open until hidden.
    /// The task ends when the UI thread has handled the request, or is cancelled when the UI thread ends.
    /// </summary>
    public Func<Task>? CloseRequested { get; set; }

    /// <summary>Event that <see cref="RequestFrame"/> resets until a frame of the current size was presented.</summary>
    public ManualResetEvent FramePresented { get; } = new(true);

    /// <summary>Size of the content in pixels.</summary>
    public Size Size
    {
        get
        {
            lock (StateLock)
            {
                return size;
            }
        }
    }

    /// <summary>Scale of the display that the window is on, 1 for 100%.</summary>
    public float Scale
    {
        get
        {
            lock (StateLock)
            {
                return scale;
            }
        }
    }

    /// <summary>Title bar of the last presented frame, or empty before the first one.</summary>
    public TitleBar TitleBar
    {
        get
        {
            lock (StateLock)
            {
                return titleBar;
            }
        }
    }

    /// <summary>Time between two refreshes of the display that the window is on.</summary>
    public TimeSpan RefreshInterval
    {
        get
        {
            lock (StateLock)
            {
                return refreshInterval;
            }
        }
        set
        {
            lock (StateLock)
            {
                refreshInterval = value;
            }
        }
    }

    public bool IsMinimized
    {
        get => isMinimized;
        set => isMinimized = value;
    }

    /// <summary>Sets the size and scale, and requests a new frame.</summary>
    public void RequestFrame(Size newSize, float newScale)
    {
        lock (StateLock)
        {
            size = newSize;
            scale = newScale;
            FramePresented.Reset();
        }

        FrameNeeded?.Invoke();
    }

    /// <summary>Stores the title bar of a presented frame, and sets <see cref="FramePresented"/> if the size is current. UI thread only.</summary>
    public void OnPresented(Size presentedSize, TitleBar presentedTitleBar)
    {
        lock (StateLock)
        {
            titleBar = presentedTitleBar;

            if (presentedSize == size)
            {
                FramePresented.Set();
            }
        }
    }

    public void Dispose() => FramePresented.Dispose();
}
