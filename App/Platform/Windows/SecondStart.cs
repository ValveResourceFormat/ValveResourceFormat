using System.Runtime.Versioning;
using System.Text;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.DataExchange;
using Windows.Win32.UI.WindowsAndMessaging;

namespace ValveResourceFormat.App.Platform;

/// <summary>Start of the app with files that a running app can open. Only finds an app on the same desktop of Windows.</summary>
[SupportedOSPlatform("windows10.0.19041")]
internal static unsafe class SecondStart
{
    /// <summary>Longest wait for the answer of the running app, in milliseconds.</summary>
    private const uint AnswerTimeout = 1000;

    /// <summary>Whether an app runs, also while it closes. Doesn't find one that still starts or that an agent drives.</summary>
    /// <param name="windowTitle">Title of the hidden window of the app.</param>
    public static bool IsAppRunning(string windowTitle) => !FindNextWindow(windowTitle, HWND.Null).IsNull;

    /// <summary>Finds the hidden window of the next app, from the last started one to the first.</summary>
    /// <param name="title">Title of the window.</param>
    /// <param name="window">Window of the app before, or null for the first search.</param>
    private static HWND FindNextWindow(string title, HWND window) => PInvoke.FindWindowEx(HWND.HWND_MESSAGE, window, null, title);

    /// <summary>Hands the arguments over to the last started app that takes them. One that closes refuses.</summary>
    /// <param name="windowTitle">Title of the hidden window of the apps.</param>
    /// <param name="args">Paths and links to open.</param>
    /// <returns>False when no app takes them.</returns>
    public static bool TryHandOver(string windowTitle, string[] args)
    {
        var window = FindNextWindow(windowTitle, HWND.Null);

        while (!window.IsNull)
        {
            if (TrySend(window, args))
            {
                return true;
            }

            window = FindNextWindow(windowTitle, window);
        }

        return false;
    }

    private static bool TrySend(HWND window, string[] args)
    {
        uint processId;

        if (PInvoke.GetWindowThreadProcessId(window, &processId) == 0)
        {
            return false;
        }

        // Only the process that the user has just started may pass on the foreground
        PInvoke.AllowSetForegroundWindow(processId);

        var bytes = Encoding.UTF8.GetBytes(StartArguments.Join(args));

        fixed (byte* pointer = bytes)
        {
            var data = new COPYDATASTRUCT
            {
                cbData = (uint)bytes.Length,
                lpData = pointer,
            };

            nuint hasTaken = 0;
            var hasAnswered = PInvoke.SendMessageTimeout(window, PInvoke.WM_COPYDATA, default, (nint)(&data), SEND_MESSAGE_TIMEOUT_FLAGS.SMTO_ABORTIFHUNG, AnswerTimeout, &hasTaken);

            return hasAnswered != 0 && hasTaken != 0;
        }
    }
}
