using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using SDL;
using static SDL.SDL3;

namespace ValveResourceFormat.App.Platform;

/// <summary>Native dialog to choose files or a folder, or to save a file. SDL runs each dialog on a separate thread.</summary>
internal sealed class FileDialog
{
    private readonly TaskCompletionSource<IReadOnlyList<string>> Closing = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>File types for SDL, which reads them until the dialog closes. Null for a folder dialog.</summary>
    private unsafe SDL_DialogFileFilter* Filters;
    private int FilterCount;

    /// <summary>Task that ends with the full paths, or without any after a cancel.</summary>
    public Task<IReadOnlyList<string>> Paths => Closing.Task;

    /// <summary>Index of the chosen type, or null when the system doesn't tell. Set before the end of <see cref="Paths"/>.</summary>
    private int? TypeIndex;

    /// <summary>Opens the dialog for files. Main thread only.</summary>
    /// <inheritdoc cref="IPlatform.OpenFiles" path="/param"/>
    public void OpenFiles(PlatformWindow window, string? title, IReadOnlyList<FileType> types, string folder, bool allowsMany)
    {
        SetFilters(types);
        Show(SDL_FileDialogType.SDL_FILEDIALOG_OPENFILE, window, GetLocation(folder), allowsMany, title);
    }

    /// <summary>Opens the dialog for folders. Main thread only.</summary>
    /// <inheritdoc cref="IPlatform.OpenFolder" path="/param"/>
    public void OpenFolder(PlatformWindow window, string? title, string folder, bool allowsMany)
        => Show(SDL_FileDialogType.SDL_FILEDIALOG_OPENFOLDER, window, GetLocation(folder), allowsMany, title);

    /// <summary>Opens the dialog to save a file. Main thread only.</summary>
    /// <inheritdoc cref="IPlatform.SaveFile" path="/param"/>
    public void SaveFile(PlatformWindow window, string title, string name, IReadOnlyList<FileType> types, string folder)
    {
        SetFilters(types);
        Show(SDL_FileDialogType.SDL_FILEDIALOG_SAVEFILE, window, GetLocation(folder) + name, allowsMany: false, title);
    }

    private unsafe void SetFilters(IReadOnlyList<FileType> types)
    {
        FilterCount = types.Count;
        Filters = (SDL_DialogFileFilter*)NativeMemory.Alloc((nuint)FilterCount, (nuint)sizeof(SDL_DialogFileFilter));

        for (var i = 0; i < FilterCount; i++)
        {
            Filters[i].name = (byte*)Marshal.StringToCoTaskMemUTF8(types[i].Name);
            Filters[i].pattern = (byte*)Marshal.StringToCoTaskMemUTF8(types[i].Extensions);
        }
    }

    private unsafe void Show(SDL_FileDialogType type, PlatformWindow owner, string? location, bool allowsMany, string? title = null)
    {
        // SDL copies everything but the filters before the call returns
        var properties = SDL_CreateProperties();
        SDL_SetPointerProperty(properties, SDL_PROP_FILE_DIALOG_WINDOW_POINTER, owner.Handle);
        SDL_SetPointerProperty(properties, SDL_PROP_FILE_DIALOG_FILTERS_POINTER, (nint)Filters);
        SDL_SetNumberProperty(properties, SDL_PROP_FILE_DIALOG_NFILTERS_NUMBER, FilterCount);
        SDL_SetStringProperty(properties, SDL_PROP_FILE_DIALOG_LOCATION_STRING, location);
        SDL_SetStringProperty(properties, SDL_PROP_FILE_DIALOG_TITLE_STRING, title);
        SDL_SetBooleanProperty(properties, SDL_PROP_FILE_DIALOG_MANY_BOOLEAN, allowsMany);

        var self = GCHandle.ToIntPtr(GCHandle.Alloc(this));
        SDL_ShowFileDialogWithProperties(type, &OnClosed, self, properties);
        SDL_DestroyProperties(properties);
    }

    /// <summary>Waits for the end of a dialog to save a file.</summary>
    /// <returns>Choice of the user, or null after a cancel.</returns>
    public async Task<ChosenFile?> WaitForFileAsync()
    {
        var paths = await Paths;
        return paths.Count > 0 ? new ChosenFile(paths[0], TypeIndex) : null;
    }

    /// <summary>Converts a folder for SDL, where the part behind the last separator is the name of a file.</summary>
    /// <returns>Folder with one separator at the end, or null for an empty one.</returns>
    private static string? GetLocation(string folder)
    {
        if (folder.Length == 0)
        {
            return null;
        }

        var location = folder.Replace('/', Path.DirectorySeparatorChar);

        // Windows refuses a second separator, and the root of a drive ends with one already
        return Path.EndsInDirectorySeparator(location) ? location : location + Path.DirectorySeparatorChar;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static unsafe void OnClosed(nint self, byte** files, int filter)
    {
        var handle = GCHandle.FromIntPtr(self);
        var dialog = (FileDialog)handle.Target!;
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

        dialog.TypeIndex = filter >= 0 ? filter : null;
        dialog.Closing.SetResult(paths);
    }

    private unsafe void FreeFilters()
    {
        for (var i = 0; i < FilterCount; i++)
        {
            Marshal.FreeCoTaskMem((nint)Filters[i].name);
            Marshal.FreeCoTaskMem((nint)Filters[i].pattern);
        }

        NativeMemory.Free(Filters);
    }
}
