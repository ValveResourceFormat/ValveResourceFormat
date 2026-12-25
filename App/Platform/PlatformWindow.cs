using System.Drawing;
using System.Threading;
using System.Threading.Tasks;

namespace Source2Viewer.Platform;

/// <summary>A window of the system. The main thread writes its state, and the UI thread reads it and draws.</summary>
/// <param name="handle">The window of SDL.</param>
/// <param name="context">The OpenGL context that was made with this window.</param>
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

    /// <summary>Handler that the main thread calls when the window has to be drawn again.</summary>
    public Action? FrameNeeded { get; set; }

    /// <summary>
    /// Handler that the main thread calls when the user closes the window, which stays open until somebody hides it.
    /// Its task ends when the UI thread has begun with the request, and is cancelled when that thread runs no more work.
    /// </summary>
    public Func<Task>? CloseRequested { get; set; }

    /// <summary>Event that is set, except from <see cref="RequestFrame"/> until a frame of the current size was presented.</summary>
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

    /// <summary>The title bar of the last frame that was presented, or an empty one before that.</summary>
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

    /// <summary>Sets the size and scale, and asks for a frame of them.</summary>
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

    /// <summary>Keeps the title bar of a frame and ends the wait for its size. The UI thread calls it after presenting the frame.</summary>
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
