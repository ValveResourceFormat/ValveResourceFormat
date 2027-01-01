using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using ValveResourceFormat.UI.Base;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.DataExchange;
using Windows.Win32.UI.WindowsAndMessaging;

namespace ValveResourceFormat.App.Platform;

/// <summary>
/// Hidden message-only window that runs the queue of the main thread, and takes the files of a <see cref="SecondStart"/>.
/// Works in every message loop, also in the modal ones while a window is dragged or resized.
/// </summary>
[SupportedOSPlatform("windows10.0.19041")]
internal sealed unsafe class MessageWindow : IDisposable
{
    private const string ClassName = "Source2Viewer_Message_Window";
    private const uint RunQueueMessage = PInvoke.WM_APP;

    // Static for WndProc, because there is only one MessageWindow per process
    private static ThreadQueue? Queue;

    /// <summary>Callback for the arguments of a second start, which returns whether the app takes them. Null while the app takes none.</summary>
    private static Func<string[], bool>? OpenFiles;

    /// <summary>Handle of the window, which is also the clipboard owner of copied text.</summary>
    public HWND Handle { get; }

    public MessageWindow(ThreadQueue queue)
    {
        Queue = queue;

        fixed (char* className = ClassName)
        {
            WindowClass.Register(className, &WndProc);
            Handle = PInvoke.CreateWindowEx(0, className, null, 0, 0, 0, 0, 0, HWND.HWND_MESSAGE, HMENU.Null, WindowClass.Instance, null);
        }

        WindowClass.ThrowOnError(!Handle.IsNull);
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

        if (msg == PInvoke.WM_COPYDATA)
        {
            var hasTaken = OnFiles((COPYDATASTRUCT*)lParam.Value);
            return new LRESULT(hasTaken ? 1 : 0);
        }

        return PInvoke.DefWindowProc(hwnd, msg, wParam, lParam);
    }

    /// <summary>Reads the arguments of a second start, which any program of the user can send.</summary>
    /// <returns>Whether the app takes the arguments. Otherwise the second start opens the files.</returns>
    private static bool OnFiles(COPYDATASTRUCT* data)
    {
        if (OpenFiles == null)
        {
            return false;
        }

        try
        {
            var bytes = new ReadOnlySpan<byte>(data->lpData, checked((int)data->cbData));
            var files = StartArguments.Split(Encoding.UTF8.GetString(bytes));
            return files.Length == 0 || OpenFiles(files);
        }
        catch (Exception e)
        {
            // An exception in a native callback would end the process
            Log.Error(nameof(MessageWindow), $"Failed to handle forwarded arguments: {e}");
            return true;
        }
    }

    /// <summary>Lets a second start find the window from now on.</summary>
    /// <param name="title">Title that the other app looks for.</param>
    /// <param name="open">Value of <see cref="OpenFiles"/>.</param>
    public void TakeFiles(string title, Func<string[], bool> open)
    {
        OpenFiles = open;
        PInvoke.SetWindowText(Handle, title);
    }

    /// <summary>Refuses the files of a second start. The title stays, because an uninstall has to find the app until the process ends.</summary>
    public static void StopTakingFiles() => OpenFiles = null;

    public void Dispose()
    {
        PInvoke.DestroyWindow(Handle);
        Queue = null;
        OpenFiles = null;
    }
}
