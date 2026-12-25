using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Source2Viewer.UI.Base;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Source2Viewer.Platform;

/// <summary>
/// Hidden message-only window that runs the queue of the main thread. Every loop of Windows calls it,
/// so it also works while someone drags or resizes a window.
/// </summary>
[SupportedOSPlatform("windows10.0.19041")]
internal sealed unsafe class MessageWindow : IDisposable
{
    private const string ClassName = "Source2Viewer_Main_Window";
    private const uint RunQueueMessage = PInvoke.WM_APP;

    // The window class holds the static WndProc, and there is only ever one MessageWindow
    // per process, so its queue is stored statically.
    private static ThreadQueue? Queue;

    private readonly HINSTANCE hInstance;

    /// <summary>Handle of this window, which also owns the text that the app copies.</summary>
    public HWND Handle { get; }

    public MessageWindow(ThreadQueue queue)
    {
        Queue = queue;

        // Marshal.GetHINSTANCE is not single file publish compatible
        hInstance = (HINSTANCE)PInvoke.GetModuleHandle(default(PCWSTR)).Value;

        fixed (char* className = ClassName)
        {
            var wndClass = new WNDCLASSEXW
            {
                cbSize = (uint)sizeof(WNDCLASSEXW),
                lpfnWndProc = &WndProc,
                hInstance = hInstance,
                lpszClassName = className,
            };

            if (PInvoke.RegisterClassEx(in wndClass) == 0)
            {
                throw new Win32Exception(Marshal.GetLastPInvokeError());
            }

            Handle = PInvoke.CreateWindowEx(0, className, null, 0, 0, 0, 0, 0, HWND.HWND_MESSAGE, HMENU.Null, hInstance, null);
        }

        if (Handle.IsNull)
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError());
        }
    }

    /// <summary>Makes the main thread run its queue. Any thread may call it.</summary>
    public void Wake() => PInvoke.PostMessage(Handle, RunQueueMessage, 0, 0);

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static LRESULT WndProc(HWND hwnd, uint msg, WPARAM wParam, LPARAM lParam)
    {
        if (msg == RunQueueMessage)
        {
            // An exception ends the process, as it does on any other thread
            try
            {
                Queue?.RunPending();
            }
            catch (Exception e) when (SdlPlatform.IsBoxOnMainThread)
            {
                // The exception would take away the box of the error before
                Log.Error(nameof(MessageWindow), $"Failed while an error box is open: {e}");
            }

            return default;
        }

        return PInvoke.DefWindowProc(hwnd, msg, wParam, lParam);
    }

    public void Dispose()
    {
        PInvoke.DestroyWindow(Handle);

        fixed (char* className = ClassName)
        {
            PInvoke.UnregisterClass(className, hInstance);
        }

        Queue = null;
    }
}
