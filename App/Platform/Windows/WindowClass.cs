using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace ValveResourceFormat.App.Platform;

/// <summary>Registers the window classes of the app, which stay until the end of the process.</summary>
[SupportedOSPlatform("windows10.0.19041")]
internal static unsafe class WindowClass
{
    /// <summary>Module that owns the classes and their windows.</summary>
    public static HINSTANCE Instance { get; } = (HINSTANCE)NativeLibrary.GetMainProgramHandle();

    /// <summary>Registers a class. Call once for each name.</summary>
    /// <param name="name">Name of the class, which ends with a null character.</param>
    /// <param name="procedure">Window procedure.</param>
    /// <param name="cursor">Cursor above the windows, or the default value for none.</param>
    public static void Register(char* name, delegate* unmanaged[Stdcall]<HWND, uint, WPARAM, LPARAM, LRESULT> procedure, HCURSOR cursor = default)
    {
        var wndClass = new WNDCLASSEXW
        {
            cbSize = (uint)sizeof(WNDCLASSEXW),
            lpfnWndProc = procedure,
            hInstance = Instance,
            hCursor = cursor,
            lpszClassName = name,
        };

        ThrowOnError(PInvoke.RegisterClassEx(in wndClass) != 0);
    }

    /// <summary>Throws the last error of Windows. Call right after a function that has failed.</summary>
    public static void ThrowOnError(bool succeeded)
    {
        if (!succeeded)
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError());
        }
    }
}
