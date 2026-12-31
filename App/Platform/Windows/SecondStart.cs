using System.IO;
using System.Runtime.Versioning;
using System.Text;
using ValveResourceFormat.IO;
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

    /// <summary>Hands the arguments over to the running app that was started last.</summary>
    /// <param name="windowTitle">Title of the hidden window of that app.</param>
    /// <param name="args">Paths and links to open.</param>
    /// <returns>False when no app takes them.</returns>
    public static bool TryHandOver(string windowTitle, string[] args)
    {
        var window = PInvoke.FindWindowEx(HWND.HWND_MESSAGE, HWND.Null, null, windowTitle);

        if (window.IsNull)
        {
            return false;
        }

        uint processId;

        if (PInvoke.GetWindowThreadProcessId(window, &processId) == 0)
        {
            return false;
        }

        // Only the process that the user has just started may pass on the foreground
        PInvoke.AllowSetForegroundWindow(processId);

        var text = string.Join('\0', Array.ConvertAll(args, GetFullPath));
        var bytes = Encoding.UTF8.GetBytes(text);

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

    /// <summary>Gets the full path of a file, also of a missing one, because the running app has another current folder. Keeps <c>vpk:</c> links and <c>steam:</c> paths.</summary>
    private static string GetFullPath(string arg)
    {
        var isFile = !VpkLink.IsVpkLink(arg) && !GameFolderLocator.IsSteamAppPath(arg) && !string.IsNullOrWhiteSpace(arg);
        return isFile ? Path.GetFullPath(arg) : arg;
    }
}
