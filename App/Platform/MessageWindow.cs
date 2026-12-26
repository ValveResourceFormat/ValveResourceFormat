using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using ValveResourceFormat.UI.Base;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace ValveResourceFormat.App.Platform;

/// <summary>
/// Hidden message-only window that runs the queue of the main thread.
/// Works in every message loop, also in the modal ones while a window is dragged or resized.
/// </summary>
[SupportedOSPlatform("windows10.0.19041")]
internal sealed unsafe class MessageWindow : IDisposable
{
    private const string ClassName = "Source2Viewer_Main_Window";
    private const uint RunQueueMessage = PInvoke.WM_APP;

    // Static for WndProc, because there is only one MessageWindow per process
    private static ThreadQueue? Queue;

    private readonly HINSTANCE Instance;

    /// <summary>Handle of the window, which is also the clipboard owner of copied text.</summary>
    public HWND Handle { get; }

    public MessageWindow(ThreadQueue queue)
    {
        Queue = queue;

        // Marshal.GetHINSTANCE is not single file publish compatible
        Instance = (HINSTANCE)PInvoke.GetModuleHandle(default(PCWSTR)).Value;

        fixed (char* className = ClassName)
        {
            var wndClass = new WNDCLASSEXW
            {
                cbSize = (uint)sizeof(WNDCLASSEXW),
                lpfnWndProc = &WndProc,
                hInstance = Instance,
                lpszClassName = className,
            };

            if (PInvoke.RegisterClassEx(in wndClass) == 0)
            {
                throw new Win32Exception(Marshal.GetLastPInvokeError());
            }

            Handle = PInvoke.CreateWindowEx(0, className, null, 0, 0, 0, 0, 0, HWND.HWND_MESSAGE, HMENU.Null, Instance, null);
        }

        if (Handle.IsNull)
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError());
        }
    }

    /// <summary>Makes the main thread run the queue. Can be called from any thread.</summary>
    public void Wake() => PInvoke.PostMessage(Handle, RunQueueMessage, 0, 0);

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static LRESULT WndProc(HWND hwnd, uint msg, WPARAM wParam, LPARAM lParam)
    {
        if (msg == RunQueueMessage)
        {
            // Let an exception end the process, unless an error box is open
            try
            {
                Queue?.RunPending();
            }
            catch (Exception e) when (SdlPlatform.IsBoxOnMainThread)
            {
                // Ending the process would close the box of the first error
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
            PInvoke.UnregisterClass(className, Instance);
        }

        Queue = null;
    }
}
