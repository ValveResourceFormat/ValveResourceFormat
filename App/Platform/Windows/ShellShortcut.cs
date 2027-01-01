using System.Runtime.Versioning;
using Windows.Win32;
using Windows.Win32.System.Com;
using Windows.Win32.UI.Shell;

namespace ValveResourceFormat.App.Platform;

/// <summary>Shortcut file of Windows.</summary>
[SupportedOSPlatform("windows10.0.19041")]
internal static unsafe class ShellShortcut
{
    /// <summary>Creates a shortcut to an executable, or overwrites an existing one.</summary>
    /// <param name="path">Path of the shortcut, with the extension <c>.lnk</c>.</param>
    /// <param name="exePath">Executable to start.</param>
    /// <param name="description">Text of the tooltip.</param>
    public static void Create(string path, string exePath, string description)
    {
        IPersistFile* file = null;
        PInvoke.CoCreateInstance(typeof(ShellLink).GUID, null, CLSCTX.CLSCTX_INPROC_SERVER, out IShellLinkW* link).ThrowOnFailure();

        try
        {
            link->SetPath(exePath);
            link->SetDescription(description);

            var fileId = typeof(IPersistFile).GUID;
            link->QueryInterface(&fileId, (void**)&file).ThrowOnFailure();
            file->Save(path, true);
        }
        finally
        {
            if (file != null)
            {
                file->Release();
            }

            link->Release();
        }
    }
}
