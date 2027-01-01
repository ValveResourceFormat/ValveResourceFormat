using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using System.Runtime.Versioning;
using System.Text;
using System.Threading.Tasks;
using SDL;
using ValveResourceFormat.UI.Base;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.Com;
using Windows.Win32.System.Ole;
using Windows.Win32.UI.Shell;
using static SDL.SDL3;

namespace ValveResourceFormat.App.Platform;

/// <summary>Methods of <c>IDropTarget</c>, which Windows calls. An exception becomes an error code for Windows.</summary>
[GeneratedComInterface]
[Guid("00000122-0000-0000-C000-000000000046")]
internal unsafe partial interface IDropTargetCallbacks
{
    /// <param name="data">Pointer to the <c>IDataObject</c> of the drag.</param>
    /// <param name="keys">Held keys and mouse buttons.</param>
    /// <param name="point"><c>POINTL</c> on the screen, which is passed as one value of 8 bytes.</param>
    /// <param name="effect">Effects that the source allows, replaced by the one of a drop.</param>
    void DragEnter(nint data, uint keys, long point, uint* effect);

    void DragOver(uint keys, long point, uint* effect);

    void DragLeave();

    void Drop(nint data, uint keys, long point, uint* effect);
}

/// <summary>Takes files and text that the user drags from other programs onto the main window. Main thread only.</summary>
[SupportedOSPlatform("windows10.0.19041")]
[GeneratedComClass]
internal sealed unsafe partial class DropTarget(PlatformWindow window) : IDropTargetCallbacks
{
    /// <summary>Content of the current drag, or null for none that can be dropped.</summary>
    private DraggedPaths? Dragged;

    /// <summary>Result of <see cref="PlatformWindow.DragEntered"/> for <see cref="Dragged"/>, or null.</summary>
    private Task<bool>? Answer;

    /// <summary>Makes a window take drops, until <c>RevokeDragDrop</c>.</summary>
    public static void Register(HWND hwnd, PlatformWindow window)
    {
        // Remove the target of SDL, because a window can have only one
        SDL_SetEventEnabled((uint)SDL_EventType.SDL_EVENT_DROP_FILE, false);
        SDL_SetEventEnabled((uint)SDL_EventType.SDL_EVENT_DROP_TEXT, false);

        PInvoke.OleInitialize(null);

        var target = ComInterfaceMarshaller<IDropTargetCallbacks>.ConvertToUnmanaged(new DropTarget(window));
        var result = PInvoke.RegisterDragDrop(hwnd, (IDropTarget*)target);

        // Windows holds a reference of its own
        ComInterfaceMarshaller<IDropTargetCallbacks>.Free(target);

        if (result.Failed)
        {
            Log.Error(nameof(DropTarget), $"Files can't be dropped on the window: {result}");
        }
    }

    public void DragEnter(nint data, uint keys, long point, uint* effect)
    {
        *effect = (uint)DROPEFFECT.DROPEFFECT_NONE;
        Clear();
        Dragged = Read((IDataObject*)data);

        if (Dragged != null)
        {
            Answer = window.DragEntered?.Invoke(Dragged);
        }
    }

    public void DragOver(uint keys, long point, uint* effect) => *effect = (uint)GetEffect((DROPEFFECT)(*effect));

    public void DragLeave() => Clear();

    public void Drop(nint data, uint keys, long point, uint* effect)
    {
        *effect = (uint)GetEffect((DROPEFFECT)(*effect));

        if (Dragged != null)
        {
            window.Dropped?.Invoke(Dragged);
        }

        Clear();
    }

    private void Clear()
    {
        Dragged = null;
        Answer = null;
    }

    /// <summary>Gets the effect of a drop, which is none until the <see cref="Answer"/> is there.</summary>
    private DROPEFFECT GetEffect(DROPEFFECT allowed)
    {
        if (Answer is not { IsCompletedSuccessfully: true, Result: true })
        {
            return DROPEFFECT.DROPEFFECT_NONE;
        }

        if (allowed.HasFlag(DROPEFFECT.DROPEFFECT_COPY))
        {
            return DROPEFFECT.DROPEFFECT_COPY;
        }

        // The source can delete files after a move
        return Dragged!.IsText ? allowed & DROPEFFECT.DROPEFFECT_MOVE : DROPEFFECT.DROPEFFECT_NONE;
    }

    /// <summary>Reads the files of a drag, or the text of one without files.</summary>
    /// <returns>Null without both.</returns>
    private static DraggedPaths? Read(IDataObject* data)
    {
        if (ReadFiles(data) is { } files)
        {
            return new DraggedPaths(files, IsText: false);
        }

        if (ReadText(data) is not { } text)
        {
            return null;
        }

        // The memory can be larger than the text
        var end = text.IndexOf('\0', StringComparison.Ordinal);
        var lines = (end < 0 ? text : text[..end]).Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
        return new DraggedPaths(lines, IsText: true);
    }

    private static string[]? ReadFiles(IDataObject* data)
    {
        if (!TryGetMemory(data, (uint)CLIPBOARD_FORMAT.CF_HDROP, out var medium))
        {
            return null;
        }

        var drop = (HDROP)medium.u.hGlobal.Value;
        var files = new string[PInvoke.DragQueryFile(drop, uint.MaxValue, null, 0)];

        for (var i = 0u; i < files.Length; i++)
        {
            var path = new char[PInvoke.DragQueryFile(drop, i, null, 0) + 1];
            var length = PInvoke.DragQueryFile(drop, i, path);
            files[i] = new string(path, 0, (int)length);
        }

        PInvoke.ReleaseStgMedium(&medium);
        return files;
    }

    private static string? ReadText(IDataObject* data)
    {
        if (ReadBytes(data, (uint)CLIPBOARD_FORMAT.CF_UNICODETEXT) is { } characters)
        {
            return Encoding.Unicode.GetString(characters);
        }

        if (ReadBytes(data, (uint)CLIPBOARD_FORMAT.CF_TEXT) is not { } bytes)
        {
            return null;
        }

        fixed (byte* start = bytes)
        {
            return Marshal.PtrToStringAnsi((nint)start, bytes.Length);
        }
    }

    private static byte[]? ReadBytes(IDataObject* data, uint format)
    {
        if (!TryGetMemory(data, format, out var medium))
        {
            return null;
        }

        var memory = medium.u.hGlobal;
        var bytes = new ReadOnlySpan<byte>(PInvoke.GlobalLock(memory), (int)PInvoke.GlobalSize(memory)).ToArray();
        PInvoke.GlobalUnlock(memory);
        PInvoke.ReleaseStgMedium(&medium);
        return bytes;
    }

    /// <summary>Gets one format of a drag as global memory, which the caller frees with <c>ReleaseStgMedium</c>.</summary>
    /// <returns>False when the source doesn't have the format.</returns>
    private static bool TryGetMemory(IDataObject* data, uint format, out STGMEDIUM medium)
    {
        var request = new FORMATETC
        {
            cfFormat = (ushort)format,
            dwAspect = (uint)DVASPECT.DVASPECT_CONTENT,
            lindex = -1,
            tymed = (uint)TYMED.TYMED_HGLOBAL,
        };

        fixed (STGMEDIUM* result = &medium)
        {
            return data->GetData(&request, result).Succeeded;
        }
    }
}
