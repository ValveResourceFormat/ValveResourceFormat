using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using ValvePak;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.UI.Syntax;
using ValveResourceFormat.UI.Text;

namespace ValveResourceFormat.App.PackageBrowser;

/// <summary>Text with the sizes, counts and checksums of a whole package.</summary>
internal static class PackageMetadata
{
    /// <summary>Opens a tab behind all others once the text is ready. An error shows in the tab of the package, and no other tab opens.</summary>
    /// <param name="packageTab">Tab of the package.</param>
    public static void Open(Tab packageTab) => packageTab.Jobs.Start("View package metadata", async job =>
    {
        var context = packageTab.Context!;
        var document = await job.RunLong(() =>
        {
            var text = CreateText(context.CurrentPackage!, context.DisplayPath);
            return new TextDocument(new TextBlock(text.AsMemory(), SyntaxLanguage.KeyValues));
        });

        var app = packageTab.App;
        var label = new TabLabel($"{Path.GetFileName(context.FileName)} metadata", context.DisplayPath, AppIcons.Icons["VPKMetadata"]);

        app.ActiveTabs.AddLast(new Tab(app, label, (tab, _) => Task.FromResult<View>(new TextView(tab, document)))
        {
            OpenedFrom = packageTab,
        });
    });

    /// <summary>Counts all files, and reads the sizes of the chunk files from the disk.</summary>
    /// <param name="package">Opened package.</param>
    /// <param name="displayPath">Path to show for a package that isn't on disk.</param>
    private static string CreateText(Package package, string displayPath)
    {
        var text = new StringBuilder();
        var files = package.Entries?.Values.SelectMany(static entries => entries).ToArray() ?? [];

        // The sections are all that is known about a package inside of another one
        var directoryFileSize = package.FilePath != null
            ? new FileInfo(package.FilePath).Length
            : (long)package.HeaderSize + package.TreeSize + package.FileDataSectionSize + package.ArchiveMD5SectionSize + package.OtherMD5SectionSize + package.SignatureSectionSize;

        AppendDirectoryFile(text, package, displayPath, directoryFileSize);
        text.AppendLine();
        AppendFiles(text, package, files);
        text.AppendLine();
        AppendChecksum(text, "Tree MD5", package.TreeChecksum);
        AppendChecksum(text, "Archive MD5 section MD5", package.ArchiveMD5EntriesChecksum);
        AppendChecksum(text, "Whole file MD5", package.WholeFileChecksum);
        text.AppendLine(CultureInfo.InvariantCulture, $"Chunk hash fractions: {package.AccessPackFileHashes.Count}");
        AppendChunkFiles(text, package, files, directoryFileSize);
        return text.ToString();
    }

    private static void AppendSize(StringBuilder text, string name, long size)
        => text.AppendLine(CultureInfo.InvariantCulture, $"{name}: {size} bytes ({HumanReadableByteSizeFormatter.Format(size)})");

    /// <summary>Appends a checksum, unless the package has none.</summary>
    private static void AppendChecksum(StringBuilder text, string name, byte[]? checksum)
    {
        if (checksum != null)
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"{name}: {Convert.ToHexStringLower(checksum)}");
        }
    }

    private static void AppendDirectoryFile(StringBuilder text, Package package, string displayPath, long size)
    {
        var signature = package.IsSigned ? $"Yes ({package.SignatureType})" : "No";

        text.AppendLine(CultureInfo.InvariantCulture, $"Path: {package.FilePath ?? displayPath}");
        text.AppendLine(CultureInfo.InvariantCulture, $"Version: {package.Version}");
        text.AppendLine(CultureInfo.InvariantCulture, $"Signed: {signature}");
        AppendSize(text, "File size", size);
        AppendSize(text, "Header size", package.HeaderSize);
        AppendSize(text, "Directory tree size", package.TreeSize);
        AppendSize(text, "File data section size", package.FileDataSectionSize);
        AppendSize(text, "Archive MD5 section size", package.ArchiveMD5SectionSize);
        AppendSize(text, "Other MD5 section size", package.OtherMD5SectionSize);
        AppendSize(text, "Signature section size", package.SignatureSectionSize);

        if (package.PublicKey != null && package.Signature != null)
        {
            AppendSize(text, "Public key size", package.PublicKey.Length);
            AppendSize(text, "Signature size", package.Signature.Length);
        }
    }

    private static void AppendFiles(StringBuilder text, Package package, PackageEntry[] files)
    {
        text.AppendLine(CultureInfo.InvariantCulture, $"Files: {files.Length}");
        text.AppendLine(CultureInfo.InvariantCulture, $"File types: {package.Entries?.Count ?? 0}");
        text.AppendLine(CultureInfo.InvariantCulture, $"Folders: {files.Select(static file => file.DirectoryName).Distinct().Count()}");
        text.AppendLine(CultureInfo.InvariantCulture, $"Files in the directory file: {files.Count(static file => file.ArchiveIndex == Package.DirectoryArchiveIndex)}");
        AppendSize(text, "Total size of files", files.Sum(static file => file.TotalLength));
        AppendSize(text, "Preloaded bytes", files.Sum(static file => (long)file.SmallData.Length));
    }

    /// <summary>Appends the numbers of the chunk files, unless all files are in the directory file.</summary>
    private static void AppendChunkFiles(StringBuilder text, Package package, PackageEntry[] files, long directoryFileSize)
    {
        var chunks = files
            .Where(static file => file.ArchiveIndex != Package.DirectoryArchiveIndex)
            .GroupBy(static file => file.ArchiveIndex)
            .OrderBy(static chunk => chunk.Key)
            .Select(chunk => (FileCount: chunk.Count(), File: new FileInfo(package.GetChunkFilePath(chunk.Key))))
            .ToArray();

        if (chunks.Length == 0)
        {
            return;
        }

        var existing = chunks.Where(static chunk => chunk.File.Exists).ToArray();
        var fileCount = chunks.Sum(static chunk => chunk.FileCount);

        text.AppendLine();
        text.AppendLine(CultureInfo.InvariantCulture, $"Chunk files: {chunks.Length}");

        if (existing.Length < chunks.Length)
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"Missing chunk files: {chunks.Length - existing.Length}");
        }

        text.AppendLine(CultureInfo.InvariantCulture, $"Files per chunk: {(double)fileCount / chunks.Length:0.##}");

        if (existing.Length == 0)
        {
            return;
        }

        var size = existing.Sum(static chunk => chunk.File.Length);
        var smallest = existing.MinBy(static chunk => chunk.File.Length);
        var largest = existing.MaxBy(static chunk => chunk.File.Length);

        AppendSize(text, "Total size of chunk files", size);
        AppendSize(text, "Average chunk size", size / existing.Length);
        AppendSize(text, string.Create(CultureInfo.InvariantCulture, $"Smallest chunk ({smallest.File.Name}, {smallest.FileCount} files)"), smallest.File.Length);
        AppendSize(text, string.Create(CultureInfo.InvariantCulture, $"Largest chunk ({largest.File.Name}, {largest.FileCount} files)"), largest.File.Length);
        AppendSize(text, "Total package size", directoryFileSize + size);
    }
}
