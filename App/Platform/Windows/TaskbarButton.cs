using System.Runtime.Versioning;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.Com;
using Windows.Win32.UI.Shell;
using Windows.Win32.UI.WindowsAndMessaging;

namespace ValveResourceFormat.App.Platform;

/// <summary>Taskbar button of the main window. Main thread only.</summary>
[SupportedOSPlatform("windows10.0.19041")]
internal static unsafe class TaskbarButton
{
    /// <summary>Version of the icon format that <c>CreateIconFromResourceEx</c> requires.</summary>
    private const uint IconVersion = 0x00030000;

    /// <summary>Message to the main window when the taskbar has created the button, also after a restart of the taskbar.</summary>
    public static readonly uint CreatedMessage = PInvoke.RegisterWindowMessage("TaskbarButtonCreated");

    /// <summary>Taskbar, or null before the first <see cref="CreatedMessage"/>. Lives as long as the process.</summary>
    private static ITaskbarList3* Taskbar;

    /// <summary>Badge to show once the button exists, or null for none.</summary>
    private static TaskbarBadge? Badge;

    /// <summary>Shows the badge on a new button.</summary>
    /// <param name="hwnd">Handle of the main window.</param>
    public static void OnCreated(HWND hwnd)
    {
        if (Taskbar == null)
        {
            if (PInvoke.CoCreateInstance(typeof(TaskbarList).GUID, null, CLSCTX.CLSCTX_INPROC_SERVER, out ITaskbarList3* taskbar).Failed)
            {
                return;
            }

            if (taskbar->HrInit().Failed)
            {
                taskbar->Release();
                return;
            }

            Taskbar = taskbar;
        }

        ShowBadge(hwnd);
    }

    /// <summary>Changes the badge, or removes it with null.</summary>
    /// <param name="hwnd">Handle of the main window.</param>
    /// <param name="badge">Value of <see cref="Badge"/>.</param>
    public static void SetBadge(HWND hwnd, TaskbarBadge? badge)
    {
        Badge = badge;

        if (Taskbar != null)
        {
            ShowBadge(hwnd);
        }
    }

    private static void ShowBadge(HWND hwnd)
    {
        if (Badge is not { } badge)
        {
            Taskbar->SetOverlayIcon(hwnd, HICON.Null, default);
            return;
        }

        var icon = CreateIcon(badge, PInvoke.GetDpiForWindow(hwnd));

        fixed (char* description = badge.Description)
        {
            Taskbar->SetOverlayIcon(hwnd, icon, description);
        }

        // The taskbar keeps a copy
        PInvoke.DestroyIcon(icon);
    }

    private static HICON CreateIcon(TaskbarBadge badge, uint dpi)
    {
        var size = PInvoke.GetSystemMetricsForDpi(SYSTEM_METRICS_INDEX.SM_CXSMICON, dpi);
        var file = badge.Icon.EncodePng(size);

        fixed (byte* data = file)
        {
            return PInvoke.CreateIconFromResourceEx(data, (uint)file.Length, true, IconVersion, size, size, IMAGE_FLAGS.LR_DEFAULTCOLOR);
        }
    }
}
