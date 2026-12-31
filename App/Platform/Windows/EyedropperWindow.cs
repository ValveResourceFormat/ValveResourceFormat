using System.Diagnostics;
using System.Drawing;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Threading;
using System.Threading.Tasks;
using ValveResourceFormat.UI.Base;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.Input.KeyboardAndMouse;
using Windows.Win32.UI.WindowsAndMessaging;

namespace ValveResourceFormat.App.Platform;

/// <summary>
/// Invisible window over all screens that takes the mouse and the keys while the user picks a color.
/// Changes neither the mouse capture nor the pointer of the app, so nothing has to be restored after the window. Main thread only.
/// </summary>
[SupportedOSPlatform("windows10.0.19041")]
internal sealed unsafe class EyedropperWindow
{
    private const string ClassName = "Source2Viewer_Eyedropper";

    /// <summary>Lowest opacity at which a window still takes the mouse.</summary>
    private const byte Opacity = 1;

    // Static for WndProc, because the user has only one pointer
    private static EyedropperWindow? Current;

    private static bool IsClassRegistered;

    private readonly HWND Handle;
    private readonly Action<Color> Pointed;
    private readonly TaskCompletionSource<Color?> Picked = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Callback of the token that ends the picking.</summary>
    private CancellationTokenRegistration Cancelling;

    private EyedropperWindow(HWND owner, Action<Color> pointed)
    {
        Pointed = pointed;

        fixed (char* className = ClassName)
        {
            if (!IsClassRegistered)
            {
                WindowClass.Register(className, &WndProc, PInvoke.LoadCursor(default, PInvoke.IDC_ARROW));
                IsClassRegistered = true;
            }

            // Windows activates the owner again after the end
            Handle = PInvoke.CreateWindowEx(
                WINDOW_EX_STYLE.WS_EX_LAYERED | WINDOW_EX_STYLE.WS_EX_TOPMOST | WINDOW_EX_STYLE.WS_EX_TOOLWINDOW,
                className,
                null,
                WINDOW_STYLE.WS_POPUP,
                PInvoke.GetSystemMetrics(SYSTEM_METRICS_INDEX.SM_XVIRTUALSCREEN),
                PInvoke.GetSystemMetrics(SYSTEM_METRICS_INDEX.SM_YVIRTUALSCREEN),
                PInvoke.GetSystemMetrics(SYSTEM_METRICS_INDEX.SM_CXVIRTUALSCREEN),
                PInvoke.GetSystemMetrics(SYSTEM_METRICS_INDEX.SM_CYVIRTUALSCREEN),
                owner,
                HMENU.Null,
                WindowClass.Instance,
                null);
        }

        WindowClass.ThrowOnError(!Handle.IsNull);
        PInvoke.SetLayeredWindowAttributes(Handle, default, Opacity, LAYERED_WINDOW_ATTRIBUTES_FLAGS.LWA_ALPHA);

        // Keep the window out of the pixels that ReadPixel gets
        PInvoke.SetWindowDisplayAffinity(Handle, WINDOW_DISPLAY_AFFINITY.WDA_EXCLUDEFROMCAPTURE);
    }

    /// <summary>Lets the user pick a color. Ends an earlier call without a color.</summary>
    /// <param name="owner">Window that becomes active again after the end.</param>
    /// <param name="queue">Queue of the main thread.</param>
    /// <param name="pointed">Callback for the color under the pointer, after each move.</param>
    /// <param name="cancellationToken">Token that ends the picking without a color.</param>
    /// <returns>Task that ends with the color of a left click, or null when anything else has ended the picking.</returns>
    public static Task<Color?> Pick(HWND owner, ThreadQueue queue, Action<Color> pointed, CancellationToken cancellationToken)
    {
        Current?.End(null);

        var window = new EyedropperWindow(owner, pointed);
        Current = window;
        window.Cancelling = cancellationToken.Register(() => queue.Post(() => window.End(null)));

        PInvoke.ShowWindow(window.Handle, SHOW_WINDOW_CMD.SW_SHOW);

        // Without the keys, Escape would not reach the window. Windows refuses them while another app is in front.
        if (PInvoke.GetForegroundWindow() != window.Handle)
        {
            window.End(null);
        }

        return window.Picked.Task;
    }

    /// <summary>Destroys the window and returns the color. Does nothing after the first call.</summary>
    private void End(Color? color)
    {
        // DestroyWindow deactivates the window, which would end the picking again
        if (Current != this)
        {
            return;
        }

        Current = null;
        Cancelling.Unregister();
        PInvoke.DestroyWindow(Handle);
        Picked.SetResult(color);
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static LRESULT WndProc(HWND hwnd, uint msg, WPARAM wParam, LPARAM lParam)
    {
        var isHandled = Current is { } window && window.Handle == hwnd && window.OnMessage(msg, wParam);
        return isHandled ? default : PInvoke.DefWindowProc(hwnd, msg, wParam, lParam);
    }

    /// <summary>Handles a message. Only releases end the picking, or the window below would get the release.</summary>
    /// <returns>Whether Windows has nothing left to do.</returns>
    private bool OnMessage(uint msg, WPARAM wParam)
    {
        switch (msg)
        {
            case PInvoke.WM_MOUSEMOVE:
                if (ReadPixel() is { } color)
                {
                    Pointed(color);
                }

                return true;

            case PInvoke.WM_LBUTTONUP:
                End(ReadPixel());
                return true;

            case PInvoke.WM_RBUTTONUP:
            case PInvoke.WM_MBUTTONUP:
            case PInvoke.WM_XBUTTONUP:
            case PInvoke.WM_KEYUP when (VIRTUAL_KEY)wParam.Value == VIRTUAL_KEY.VK_ESCAPE:
            case PInvoke.WM_CLOSE:
            case PInvoke.WM_DESTROY:
                End(null);
                return true;

            case PInvoke.WM_ACTIVATE when (wParam.Value & ushort.MaxValue) == PInvoke.WA_INACTIVE:
                // Destroyed while still active, the window would activate the owner and not the window that the user chose
                PInvoke.PostMessage(Handle, PInvoke.WM_CLOSE, 0, 0);
                return true;

            default:
                return false;
        }
    }

    /// <summary>Reads the pixel of the screen at the pointer position of the current message. Null when Windows doesn't allow that.</summary>
    private static Color? ReadPixel()
    {
        // Signed, because a display can be to the left of or above the primary one
        var position = PInvoke.GetMessagePos();
        var x = (short)position;
        var y = (short)(position >> 16);

        var screen = PInvoke.GetDC(HWND.Null);
        var pixel = PInvoke.GetPixel(screen, x, y);
        var isReleased = PInvoke.ReleaseDC(HWND.Null, screen) != 0;
        Debug.Assert(isReleased, "Only the thread that got the device context can release it");

        if (pixel.Value == PInvoke.CLR_INVALID)
        {
            return null;
        }

        return ColorTranslator.FromWin32((int)pixel.Value);
    }
}
