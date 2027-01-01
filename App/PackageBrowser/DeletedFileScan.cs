using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using ValvePak;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.Blocks.ResourceEditInfoStructs;
using ValveResourceFormat.IO;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.Utils;

namespace ValveResourceFormat.App.PackageBrowser;

/// <summary>
/// Finds deleted files in the gaps between the files of a package, and guesses their names.
/// Looks only into the chunk files that the package still uses. For one scan, in the background.
/// </summary>
/// <param name="package">Opened package.</param>
/// <param name="progress">Progress that counts the files of the package.</param>
/// <param name="cancellationToken">Token that stops the scan with an <see cref="OperationCanceledException"/>.</param>
internal sealed class DeletedFileScan(Package package, WorkProgress progress, CancellationToken cancellationToken)
{
    private const string NothingFound = "No deleted files found";

    /// <summary>Bytes that the start of each file is a multiple of.</summary>
    private const uint Alignment = 16;

    /// <summary>Extensions of Panorama source files, whose compiled files can all have the type <c>vtxt</c>.</summary>
    private static readonly string[] PanoramaExtensions = [".vcss", ".vxml", ".vpdi", ".vjs", ".vts"];

    private readonly List<PackageEntry> Found = [];

    /// <summary>Size of all gaps so far in bytes, which starts again at 0 after 4 GiB.</summary>
    private uint GapSize;

    /// <summary>Number of files so far, with the size of all gaps.</summary>
    public string Summary => Found.Count == 0 ? NothingFound : $"Found {FormatCount(Found.Count)} ({HumanReadableByteSizeFormatter.Format(GapSize)})";

    /// <summary>Lists the deleted files in the order of the chunk files. Several can have the same path.</summary>
    public List<PackageEntry> Run()
    {
        var files = package.Entries?.Values.SelectMany(static entries => entries).ToArray() ?? [];
        var archives = files.OrderBy(static file => file.Offset).GroupBy(static file => file.ArchiveIndex).OrderBy(static archive => archive.Key);
        var processed = 0;
        var previousArchive = -1;

        progress.SetTotal(files.Length);

        foreach (var archive in archives)
        {
            if (archive.Key != Package.DirectoryArchiveIndex)
            {
                for (var unused = previousArchive + 1; unused < archive.Key; unused++)
                {
                    Log.Warn(nameof(DeletedFileScan), string.Create(CultureInfo.InvariantCulture, $"There is probably an unused {unused:D3}.vpk"));
                }

                previousArchive = archive.Key;
            }

            var gapStart = 0u;

            foreach (var file in archive)
            {
                cancellationToken.ThrowIfCancellationRequested();
                progress.Report(++processed);

                if (file.Length > 0)
                {
                    ScanGap(archive.Key, gapStart, file.Offset);
                    gapStart = file.Offset + file.Length;
                }
            }

            var archiveSize = GetArchiveSize(archive.Key);

            if (archiveSize > gapStart)
            {
                ScanGap(archive.Key, gapStart, archiveSize);
            }
        }

        Log.Info(nameof(DeletedFileScan), string.Create(CultureInfo.InvariantCulture, $"Found {Found.Count} deleted files totaling {HumanReadableByteSizeFormatter.Format(GapSize)}"));
        return Found;
    }

    /// <summary>Gets the size of the file data in a chunk file or the directory file. 0 when that fails.</summary>
    private uint GetArchiveSize(ushort archive)
    {
        try
        {
            if (archive == Package.DirectoryArchiveIndex)
            {
                using var stream = package.OpenArchiveStream(archive);
                return (uint)stream.Length;
            }

            return (uint)new FileInfo(package.GetChunkFilePath(archive)).Length;
        }
        catch (Exception e)
        {
            Log.Debug(nameof(DeletedFileScan), string.Create(CultureInfo.InvariantCulture, $"Failed to get size of archive {archive}: {e.Message}"));
            return 0;
        }
    }

    /// <summary>Adds the files of a gap, which lie behind each other.</summary>
    /// <param name="archive">Number of the chunk file.</param>
    /// <param name="offset">Start of the gap in bytes.</param>
    /// <param name="end">End of the gap in bytes. Before the start when files overlap, which ends the scan with an error.</param>
    private void ScanGap(ushort archive, uint offset, uint end)
    {
        GapSize += end - offset;

        while (offset != end)
        {
            cancellationToken.ThrowIfCancellationRequested();

            offset = (offset + Alignment - 1) & ~(Alignment - 1); // TODO: Validate this gap
            var length = end - offset;

            if (length <= Alignment)
            {
                // TODO: Verify what this gap is, seems to be null bytes
                break;
            }

            var file = ReadFile(archive, offset, length);
            Found.Add(file);
            offset += file.Length;
            progress.Report($"{Summary} so far…");
        }
    }

    /// <summary>Reads the file at the start of a gap. Data that is no resource becomes one file with the length of the gap.</summary>
    private PackageEntry ReadFile(ushort archive, uint offset, uint length)
    {
        var file = new PackageEntry
        {
            FileName = string.Create(CultureInfo.InvariantCulture, $"Archive {archive:D3} File {Found.Count + 1}"),
            DirectoryName = "Undetected filenames",
            TypeName = " ",
            CRC32 = 0,
            SmallData = [],
            ArchiveIndex = archive,
            Offset = offset,
            Length = length,
        };

        using var rented = new RentedBuffer<byte>((int)length);

        try
        {
            package.ReadEntry(file, rented.ByteArray, validateCrc: false);
            using var stream = new MemoryStream(rented.ByteArray, 0, (int)length);
            using var resource = new Resource();
            resource.Read(stream, mode: ReadMode.Deferred);

            if (resource.FullFileSize > length)
            {
                throw new InvalidDataException("Resource filesize is bigger than the gap length we found");
            }

            file.Length = resource.FullFileSize;
            SetResourceName(file, resource);
        }
        catch (Exception e)
        {
            Log.Debug(nameof(DeletedFileScan), $"Failed to parse \"{file.FileName}\": {e.Message}");

            file.FileName += string.Create(CultureInfo.InvariantCulture, $" ({length} bytes)");
            var data = rented.Span[..(int)file.Length];

            if (data.StartsWith("<!-- kv3 "u8))
            {
                file.TypeName = "kv3";
            }
            else if (!data.Contains((byte)0))
            {
                file.TypeName = "txt";
            }
        }

        return file;
    }

    /// <summary>Sets the extension from the type of a resource, and the folder and name from a source file.</summary>
    private static void SetResourceName(PackageEntry file, Resource resource)
    {
        string? extension = null;

        if (resource.ResourceType != ResourceType.Unknown)
        {
            var type = resource.ResourceType.GetExtension();
            extension = $".{type}";
            file.TypeName = $"{type}{GameFileLoader.CompiledFileSuffix}";
        }

        var path = FindSourcePath(resource.EditInfo?.InputDependencies, extension)
            ?? FindSourcePath(resource.EditInfo?.AdditionalInputDependencies, extension);

        if (path == null)
        {
            file.DirectoryName += $"{Package.DirectorySeparatorChar}{resource.ResourceType}";
            return;
        }

        if (extension == ".vtxt")
        {
            // Throws for a source file without an extension, which leaves the file without a guessed name
            file.TypeName = $"{Path.GetExtension(path)[1..]}{GameFileLoader.CompiledFileSuffix}";
        }

        if (Path.GetDirectoryName(path) is { } directory)
        {
            file.DirectoryName = directory.Length > 0 ? directory.Replace('\\', Package.DirectorySeparatorChar) : " ";
        }

        file.FileName = Path.GetFileNameWithoutExtension(path);
    }

    /// <summary>Finds the source file that fits an extension best, or returns null without any.</summary>
    /// <param name="sources">Source files, or null for none.</param>
    /// <param name="extension">Extension of the resource with the dot, or null for an unknown type.</param>
    private static string? FindSourcePath(List<InputDependency>? sources, string? extension)
    {
        if (sources is not { Count: > 0 })
        {
            return null;
        }

        // Path knows no backslash on Linux
        var paths = sources.ConvertAll(static source => source.ContentRelativeFilename.Replace('\\', Package.DirectorySeparatorChar));
        var path = paths.Find(path => Path.GetExtension(path) == extension);

        if (path == null && extension == ".vtxt")
        {
            // The compiler doesn't tell the types of Panorama files apart
            path = paths.Find(static path => PanoramaExtensions.Contains(Path.GetExtension(path)));
        }

        return path ?? paths[0];
    }

    /// <summary>Creates the top folder of the recovered files, sorted already. Slow for many files, so call in the background.</summary>
    public static PackageFolder CreateFolder(List<PackageEntry> files)
    {
        var name = files.Count == 0 ? NothingFound : $"Deleted files ({FormatCount(files.Count)} found, names are guessed)";
        var folder = new PackageFolder(name, null) { HoldsRecoveredFiles = true };

        foreach (var file in files)
        {
            folder.AddFile(file);
        }

        folder.Sort();
        return folder;
    }

    /// <summary>Counts files in words, such as "1 file" or "2 files".</summary>
    public static string FormatCount(int count) => count == 1 ? "1 file" : string.Create(CultureInfo.InvariantCulture, $"{count} files");
}
