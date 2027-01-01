using System.IO;
using System.Linq;
using System.Threading;
using ValvePak;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.IO;

namespace ValveResourceFormat.App.PackageBrowser;

/// <summary>
/// Files on disk that get into a package together. Call the methods in the background, one after another.
/// The results are for the UI thread after each call.
/// </summary>
/// <param name="package">Package of the editor.</param>
/// <param name="root">Top folder of the package.</param>
internal sealed class FileAddition(EditedPackage package, PackageFolder root)
{
    /// <summary>Path on disk for each path in the package, in the order in which the files were found.</summary>
    private readonly Dictionary<string, string> Files = [];

    /// <summary>Lines about paths that the package can't have, and about those that occur twice.</summary>
    public List<string> InvalidFiles { get; } = [];

    /// <summary>Paths in the package that have a file already.</summary>
    public List<string> ExistingFiles { get; } = [];

    /// <summary>Files that are in the package since <see cref="Add"/>.</summary>
    public List<PackageEntry> AddedFiles { get; } = [];

    /// <summary>New file for each one that <see cref="Add"/> has removed.</summary>
    public Dictionary<PackageEntry, PackageEntry> ReplacedFiles { get; } = [];

    /// <summary>Lines about files that <see cref="Add"/> has left out.</summary>
    public List<string> FailedFiles { get; } = [];

    /// <summary>Whether no valid path has been found.</summary>
    public bool IsEmpty => Files.Count == 0;

    /// <summary>Whether the package has all files already.</summary>
    public bool HasOnlyExistingFiles => ExistingFiles.Count == Files.Count;

    /// <summary>Checks the paths of the files, and finds those that exist. Nothing changes in the package.</summary>
    /// <param name="files">Path on disk of each file, and the path in the folder.</param>
    /// <param name="folderPath">Path of the folder in the package, which is empty for the top folder.</param>
    public void SetFiles(List<(string PathOnDisk, string EntryPath)> files, string folderPath)
    {
        foreach (var (pathOnDisk, entryPath) in files)
        {
            if (!Package.TryParseEntryPath($"{folderPath}{Package.DirectorySeparatorChar}{entryPath}", out var path))
            {
                InvalidFiles.Add($"{pathOnDisk}: \"{entryPath}\" is not a valid path in a VPK.");
            }
            else if (!Files.TryAdd(path, pathOnDisk))
            {
                InvalidFiles.Add($"{pathOnDisk}: \"{path}\" is also the path of {Files[path]}.");
            }
            else if (package.Find(path) != null)
            {
                ExistingFiles.Add(path);
            }
        }
    }

    /// <summary>Checks that the files fit into a package without chunk files.</summary>
    /// <param name="replaces">Whether new files replace <see cref="ExistingFiles"/>, or are left out.</param>
    /// <returns>Message for the user, or null when the files fit.</returns>
    /// <exception cref="FileNotFoundException">A file is gone by now.</exception>
    public string? GetSizeError(bool replaces)
    {
        if (package.HasChunkFiles)
        {
            return null;
        }

        var lengths = Files.Select(static file => (file.Key, new FileInfo(file.Value).Length)).ToArray();

        if (PackageFileNames.FitsIntoSingleFile(lengths, package, replaces))
        {
            return null;
        }

        var message = "These files do not fit into a VPK that is not split into chunk files, which holds at most 2 GiB. Save it with Save As and the \"Valve Pak split into chunk files\" type first.";

        if (ExistingFiles.Count == 0 || !PackageFileNames.FitsIntoSingleFile(lengths, package, !replaces))
        {
            return message;
        }

        var hint = replaces ? "Skipping the existing files would fit." : "Replacing the existing files would fit.";
        return $"{message}\n\n{hint}";
    }

    /// <summary>Adds the files to the package, and then to the folders. Goes on after a file that can't be read or stored.</summary>
    /// <param name="replaces">Whether new files replace <see cref="ExistingFiles"/>, or are left out.</param>
    /// <param name="progress">Progress that counts the files.</param>
    /// <param name="cancellationToken">Token that stops after the current file. The files before it stay.</param>
    /// <exception cref="IOException">A chunk file could not be written. The files before this error stay.</exception>
    public void Add(bool replaces, WorkProgress progress, CancellationToken cancellationToken)
    {
        var files = Files.ToList();

        if (!replaces)
        {
            var existing = ExistingFiles.ToHashSet();
            files.RemoveAll(file => existing.Contains(file.Key));
        }

        progress.SetTotal(files.Count);

        try
        {
            for (var i = 0; i < files.Count && !cancellationToken.IsCancellationRequested; i++)
            {
                var (path, pathOnDisk) = files[i];
                progress.Report(i);
                progress.Report(path);
                AddFile(path, pathOnDisk);
            }
        }
        finally
        {
            // After an error too, because the files before it are in the package
            root.ChangeFiles([.. ReplacedFiles.Keys], AddedFiles);
        }
    }

    private void AddFile(string path, string pathOnDisk)
    {
        var writesChunkFile = false;

        try
        {
            using var content = new FileStream(pathOnDisk, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            writesChunkFile = package.HasChunkFiles;

            var (added, replaced) = package.ReplaceFile(path, content);
            AddedFiles.Add(added);

            if (replaced != null)
            {
                ReplacedFiles.Add(replaced, added);
            }
        }
        catch (IOException) when (writesChunkFile)
        {
            // Files after a failed write would get wrong offsets in the chunk file
            throw;
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            FailedFiles.Add($"{pathOnDisk}: {e.Message}");
        }
    }
}
