using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using SDL;
using static SDL.SDL3;

namespace ValveResourceFormat.App.Platform;

/// <summary>Native dialog to choose files, which SDL runs on a thread of its own.</summary>
internal sealed unsafe class OpenFilesDialog
{
    private readonly TaskCompletionSource<IReadOnlyList<string>> Closing = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>File types for SDL, which reads them until the dialog closes.</summary>
    private SDL_DialogFileFilter* Filters;
    private int FilterCount;

    /// <summary>Task that ends with the full paths of the files, or without any after a cancel.</summary>
    public Task<IReadOnlyList<string>> Files => Closing.Task;

    /// <summary>Opens the dialog. Main thread only.</summary>
    /// <param name="owner">Window that takes no input until the dialog closes.</param>
    /// <param name="types">Types to choose from, of which the first one is selected.</param>
    /// <param name="folder">Folder that shows first. The system chooses one when the folder is empty or doesn't exist.</param>
    public void Open(PlatformWindow owner, IReadOnlyList<FileType> types, string folder)
    {
        FilterCount = types.Count;
        Filters = (SDL_DialogFileFilter*)NativeMemory.Alloc((nuint)FilterCount, (nuint)sizeof(SDL_DialogFileFilter));

        for (var i = 0; i < FilterCount; i++)
        {
            Filters[i].name = (byte*)Marshal.StringToCoTaskMemUTF8(types[i].Name);
            Filters[i].pattern = (byte*)Marshal.StringToCoTaskMemUTF8(types[i].Extensions);
        }

        var self = GCHandle.ToIntPtr(GCHandle.Alloc(this));
        SDL_ShowOpenFileDialog(&OnClosed, self, (SDL_Window*)owner.Handle, Filters, FilterCount, GetLocation(folder), true);
    }

    /// <summary>Converts a folder for SDL, where the part behind the last separator is the name of a file.</summary>
    /// <returns>Folder with a separator at the end, or null for an empty one.</returns>
    internal static string? GetLocation(string folder) => folder.Length == 0 ? null : folder.Replace('/', '\\') + '\\';

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnClosed(nint self, byte** files, int filter)
    {
        var handle = GCHandle.FromIntPtr(self);
        var dialog = (OpenFilesDialog)handle.Target!;
        handle.Free();

        // Nothing here may throw, because the caller is native code
        dialog.FreeFilters();

        if (files == null)
        {
            dialog.Closing.SetException(new InvalidOperationException(SDL_GetError()));
            return;
        }

        var paths = new List<string>();

        for (var file = files; *file != null; file++)
        {
            paths.Add(Marshal.PtrToStringUTF8((nint)(*file))!);
        }

        dialog.Closing.SetResult(paths);
    }

    private void FreeFilters()
    {
        for (var i = 0; i < FilterCount; i++)
        {
            Marshal.FreeCoTaskMem((nint)Filters[i].name);
            Marshal.FreeCoTaskMem((nint)Filters[i].pattern);
        }

        NativeMemory.Free(Filters);
    }
}
