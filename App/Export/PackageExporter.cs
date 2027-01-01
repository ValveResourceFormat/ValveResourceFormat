using System.IO;
using System.Threading;
using System.Threading.Tasks;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.IO;
using ValveResourceFormat.UI.Base;

namespace ValveResourceFormat.App.Export;

/// <summary>
/// Writes files of a package or from disk, as copies or decompiled. A decompiled file can have others beside it, such as textures.
/// The export goes on after a file that fails. All methods but <see cref="RunAsync"/> run on a separate thread.
/// </summary>
/// <param name="task">Task that shows the progress and the errors. The files are read through its context.</param>
/// <param name="outputFolder">Folder that everything is written to or below.</param>
/// <param name="isFlat">Whether textures and similar files go directly into the folder, without the folders of the game.</param>
internal sealed class PackageExporter(AppTask task, string outputFolder, bool isFlat)
{
    /// <summary>Number of exporters that work at the same time. Each can use several processors, and gigabytes of memory for a map.</summary>
    private const int LargestCount = 4;

    // Small files are written in a couple of chunks anyway, so reserving space up front only helps for large ones
    private const int PreallocationThreshold = 1024 * 1024;

    /// <summary>Size of the buffer of a copy in bytes, below the limit of the large object heap.</summary>
    private const int CopyBufferSize = 80 * 1024;

    /// <summary>Slots for the exporters that write at the same time. Other exporters wait for a free one.</summary>
    internal static readonly SemaphoreSlim Slots = new(LargestCount);

    private readonly VrfGuiContext Context = task.Context!;
    private readonly CancellationToken CancellationToken = task.Job.Token;

    /// <summary>Paths of files that are written already, some of them as a part of another one.</summary>
    private readonly HashSet<string> ExportedFiles = [];

    private string? LastCreatedFolder;

    /// <summary>Writes the files once less than <see cref="LargestCount"/> exporters work. Throws after a cancel, when the work has stopped.</summary>
    /// <param name="files">Files in the order of the export, listed on a separate thread. Null for a file to skip, which still counts for the progress.</param>
    /// <param name="count">Number of files, for the progress.</param>
    public async Task RunAsync(IEnumerable<FileToExport?> files, int count)
    {
        // Without job.Wait, which throws after a cancel also when it got the slot
        await Slots.WaitAsync(CancellationToken);

        try
        {
            await task.Job.RunLong(() => ExportFiles(files, count));
        }
        finally
        {
            Slots.Release();
        }
    }

    private void ExportFiles(IEnumerable<FileToExport?> files, int count)
    {
        var done = 0;
        task.Progress.SetTotal(count);

        foreach (var file in files)
        {
            CancellationToken.ThrowIfCancellationRequested();

            if (file != null && !ExportedFiles.Contains(file.Path))
            {
                TryExportFile(file);
            }

            done++;
            task.Progress.Report(done);
        }
    }

    private void TryExportFile(FileToExport file)
    {
        try
        {
            ExportFile(file);
        }
        catch (Exception e) when (!CancellationToken.IsCancellationRequested)
        {
            ReportFailure(e, file.Path, file);
        }
    }

    /// <summary>Logs the error of a file or of a part of one, and adds the error to the task.</summary>
    /// <param name="error">Error of the file.</param>
    /// <param name="path">Path of the file or part.</param>
    /// <param name="file">File that is exported.</param>
    private void ReportFailure(Exception error, string path, FileToExport file)
    {
        Log.Error(nameof(PackageExporter), $"Failed to extract '{path}': {error}");
        task.AddError(error, path, file.DisplayPath);
    }

    private void ExportFile(FileToExport file)
    {
        if (!isFlat)
        {
            task.Progress.Report(file.Path);
        }

        CreateFolder(file.OutputPath);

        if (file.Content != null)
        {
            WriteFile(file.OutputPath, file.Content);
            return;
        }

        using var stream = file.Entry != null
            ? Context.CurrentPackage!.GetMemoryMappedStreamIfPossible(file.Entry)
            : Context.OpenFile();

        if (file.Format == ExportFormat.AsIs)
        {
            Copy(stream, file.OutputPath);
            return;
        }

        using var resource = new Resource
        {
            FileName = file.Path,
        };

        resource.Read(stream);
        Context.FindGameFromResource(resource);

        if (file.Format == ExportFormat.Gltf)
        {
            ExportGltf(resource, file.OutputPath);
        }
        else
        {
            Decompile(resource, file);
        }
    }

    private void Copy(Stream stream, string outputPath)
    {
        // Without sharing, a copy onto the source file fails and changes nothing
        using var output = new FileStream(outputPath, new FileStreamOptions
        {
            Mode = FileMode.Create,
            Access = FileAccess.Write,
            Share = FileShare.None,
            PreallocationSize = stream.Length >= PreallocationThreshold ? stream.Length : 0,
        });

        var buffer = new byte[CopyBufferSize];
        int count;

        while ((count = stream.Read(buffer)) > 0)
        {
            CancellationToken.ThrowIfCancellationRequested();
            output.Write(buffer, 0, count);
        }
    }

    private void ExportGltf(Resource resource, string outputPath)
    {
        // The exporter writes the materials and textures too, so remember which files it has loaded
        var fileLoader = new TrackingFileLoader(Context);

        var exporter = new GltfModelExporter(fileLoader)
        {
            ProgressReporter = task.Progress,
        };

        exporter.Export(resource, outputPath, CancellationToken);
        ExportedFiles.UnionWith(fileLoader.LoadedFilePaths);
    }

    private void Decompile(Resource resource, FileToExport file)
    {
        // The paths in a map only match files that keep their folders
        var isFlatFile = isFlat && resource.ResourceType is not (ResourceType.Map or ResourceType.World);
        var isMedia = file.Format == ExportFormat.Media;

        using var contentFile = isMedia && resource.ResourceType == ResourceType.Texture
            ? new TextureExtract(resource) { IgnoreVtexFile = true }.ToContentFile()
            : FileExtract.Extract(resource, Context, task.Progress);

        if (contentFile.Data != null)
        {
            var outputPath = isMedia ? Path.ChangeExtension(file.OutputPath, FileExtract.GetExtension(resource)) : file.OutputPath;
            WriteFile(outputPath, contentFile.Data);
        }
        else if (isFlat && contentFile.SubFiles is [var first, ..])
        {
            // The user has picked the name of the first image or sheet, and the others keep theirs
            first.FileName = Path.GetFileName(file.OutputPath);
        }

        ExportAdditionalFiles(contentFile, file, isFlatFile);
        ExportedFiles.Add(file.Path);

        var folder = isFlatFile ? string.Empty : Path.GetDirectoryName(file.Path)!;
        ExportSubFiles(contentFile, file, folder);
    }

    private void ExportAdditionalFiles(ContentFile contentFile, FileToExport file, bool isFlatFile)
    {
        foreach (var additionalFile in contentFile.AdditionalFiles)
        {
            ExportedFiles.Add(additionalFile.FileName + GameFileLoader.CompiledFileSuffix);

            var path = additionalFile.FileName;
            var isFlatPart = isFlatFile && !additionalFile.KeepFullPath;

            if (additionalFile.Data != null)
            {
                if (isFlatPart)
                {
                    path = Path.GetFileName(path);
                }

                WritePart(path, additionalFile.Data);
            }

            var folder = isFlatPart ? string.Empty : Path.GetDirectoryName(path) ?? string.Empty;

            ExportSubFiles(additionalFile, file, folder);
            ExportAdditionalFiles(additionalFile, file, isFlatFile);
        }
    }

    /// <param name="contentFile">File with the sub files, such as a texture with its images.</param>
    /// <param name="file">File that is exported.</param>
    /// <param name="folder">Folder of <paramref name="contentFile"/> below the output folder.</param>
    private void ExportSubFiles(ContentFile contentFile, FileToExport file, string folder)
    {
        foreach (var subFile in contentFile.SubFiles)
        {
            CancellationToken.ThrowIfCancellationRequested();
            subFile.FileName = ContentFile.JoinSubFileName(folder, subFile.FileName);

            if (ExportedFiles.Contains(subFile.FileName))
            {
                continue;
            }

            byte[] data;

            try
            {
                data = subFile.Extract!();
            }
            catch (Exception e) when (!CancellationToken.IsCancellationRequested)
            {
                ReportFailure(e, subFile.FileName, file);
                continue;
            }

            if (data.Length > 0)
            {
                ExportedFiles.Add(subFile.FileName);
                WritePart(subFile.FileName, data);
            }
        }
    }

    /// <summary>Writes a file that belongs to the exported one.</summary>
    /// <param name="path">Path below the output folder.</param>
    /// <param name="data">Content of the file.</param>
    private void WritePart(string path, byte[] data)
    {
        task.Progress.Report($"+ {path}");
        WriteFile(CombineAssetFolder(outputFolder, path), data);
    }

    /// <summary>Writes finished content. Throws after a cancel, so that a file from before the export stays.</summary>
    private void WriteFile(string outputPath, byte[] data)
    {
        CancellationToken.ThrowIfCancellationRequested();
        CreateFolder(outputPath);
        File.WriteAllBytes(outputPath, data);
    }

    /// <summary>Creates the folder of a file, unless it is there.</summary>
    /// <exception cref="InvalidDataException">The file is outside of the output folder.</exception>
    private void CreateFolder(string outputPath)
    {
        ContentFile.GetPathInsideRoot(outputFolder, Path.GetRelativePath(outputFolder, outputPath));

        var folder = Path.GetDirectoryName(outputPath)!;

        // Consecutive files usually share a folder, so avoid hitting the filesystem for each one
        if (folder == LastCreatedFolder)
        {
            return;
        }

        Directory.CreateDirectory(folder);
        LastCreatedFolder = folder;
    }

    private static string CombineAssetFolder(string userFolder, string assetName)
    {
        var normalized = userFolder.Replace(Path.DirectorySeparatorChar, '/');

        // Chop the longest run of leading asset folders that the user folder already ends with
        for (var slash = assetName.LastIndexOf('/', StringComparison.Ordinal); slash > 0; slash = assetName.LastIndexOf('/', slash - 1, StringComparison.Ordinal))
        {
            if (normalized.AsSpan().EndsWith(assetName.AsSpan(0, slash))
                && (normalized.Length == slash || normalized[normalized.Length - slash - 1] == '/'))
            {
                return Path.Join(userFolder, assetName[(slash + 1)..]);
            }
        }

        return Path.Join(userFolder, assetName);
    }
}
