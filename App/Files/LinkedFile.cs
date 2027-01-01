using System.IO;
using System.Linq;
using System.Threading.Tasks;
using ValvePak;
using ValveResourceFormat.IO;
using ValveResourceFormat.UI.Base;

namespace ValveResourceFormat.App.Files;

/// <summary>Finds the file for a path on disk, a <c>steam:</c> path or a <c>vpk:</c> link.</summary>
internal static class LinkedFile
{
    /// <summary>Finds the file for a path on disk, a <c>steam:</c> path or a <c>vpk:</c> link. Opens the packages around the file.</summary>
    /// <param name="path">Path or link.</param>
    /// <param name="job">Job that searches for the file.</param>
    /// <param name="openedFrom">Context that a file on disk was opened from, or null. A link opens its own packages instead.</param>
    /// <returns>Context of the file.</returns>
    /// <exception cref="FileNotFoundException">The file doesn't exist, or a link leads to the network.</exception>
    public static async Task<VrfGuiContext> FindAsync(string path, Job job, VrfGuiContext? openedFrom = null)
    {
        // Takes many seconds for a network drive that doesn't answer
        var (packagePaths, filePath) = await job.RunLong(() => Parse(path));

        if (packagePaths.Count > 0)
        {
            return await OpenPackagesAsync(packagePaths, filePath, job);
        }

        return new VrfGuiContext(filePath, openedFrom);
    }

    /// <summary>Gets the full path of a file. A numbered part of a package gives the package beside the part.</summary>
    /// <exception cref="FileNotFoundException">The file doesn't exist.</exception>
    private static string FindFile(string path)
    {
        if (!File.Exists(path))
        {
            throw CreateMissingError(path);
        }

        var fileName = Path.GetFullPath(path);

        if (PackageFileNames.TryGetArchiveChunkDirectoryFile(fileName, out var fixedPackage))
        {
            Log.Warn(nameof(LinkedFile), $"You opened \"{Path.GetFileName(fileName)}\" but there is \"{Path.GetFileName(fixedPackage)}\"");
            fileName = fixedPackage;
        }

        return fileName;
    }

    /// <summary>Splits a path into the packages around the file, and the file. Reads the installed Steam apps for a <c>steam:</c> path.</summary>
    /// <returns>
    /// Package paths with the one on disk first, or none for a file on disk. Full path of a file on disk, or path in the last package, where the file may not exist.
    /// </returns>
    /// <exception cref="FileNotFoundException">The file on disk or the Steam app doesn't exist, or a link leads to the network.</exception>
    public static (List<string> PackagePaths, string FilePath) Parse(string path)
    {
        List<string> packagePaths = [];
        var filePath = path;
        var isLink = VpkLink.IsVpkLink(path);

        if (isLink)
        {
            (packagePaths, filePath) = VpkLink.Parse(path);

            if (packagePaths.Count == 0)
            {
                Log.Error(nameof(LinkedFile), "For vpk: protocol to work, specify a file path inside of the package, for example: \"vpk:C:/path/pak01_dir.vpk:inner/file.vmdl_c\"");
            }
        }

        var pathOnDisk = packagePaths.Count > 0 ? packagePaths[0] : filePath;

        // Links come from web pages, so they must not reach network shares or device paths
        if (isLink && IsNetworkOrDevicePath(pathOnDisk))
        {
            throw new FileNotFoundException($"Network and device paths are not opened from vpk: links: '{pathOnDisk}'.");
        }

        // Paths can be relative to a Steam app, such as "steam:730/game/csgo/pak01_dir.vpk"
        if (!GameFolderLocator.TryResolveSteamAppPath(pathOnDisk, out pathOnDisk, out var steamAppPathError))
        {
            throw new FileNotFoundException(steamAppPathError);
        }

        if (packagePaths.Count == 0)
        {
            return ([], FindFile(pathOnDisk));
        }

        packagePaths[0] = FindPackage(pathOnDisk);
        return (packagePaths, filePath);
    }

    /// <summary>Splits a link into the path of the package on disk and the path inside. Only changes the text, and never reads from the disk.</summary>
    /// <returns>Path on disk, which is the full one for a package. Path inside, which starts with the nested packages, or null for a path that is no link.</returns>
    public static (string PathOnDisk, string? EntryPath) Split(string path)
    {
        if (!VpkLink.IsVpkLink(path))
        {
            return (path, null);
        }

        var (packagePaths, filePath) = VpkLink.Parse(path);

        if (packagePaths.Count == 0)
        {
            return (filePath, null);
        }

        var pathOnDisk = Path.GetFullPath(packagePaths[0]);
        return (pathOnDisk, string.Join(':', [.. packagePaths.Skip(1), filePath]));
    }

    /// <summary>Whether a path leads to a network share or a device. Only looks at the text, because any access to such a path connects.</summary>
    public static bool IsNetworkOrDevicePath(string path)
    {
        var normalized = path.Replace('\\', '/');

        return normalized.StartsWith("//", StringComparison.Ordinal) || normalized.StartsWith("/??/", StringComparison.Ordinal);
    }

    /// <summary>Gets the full path of a package. A missing part of a split package gives the <c>_dir.vpk</c>.</summary>
    private static string FindPackage(string path)
    {
        if (File.Exists(path))
        {
            return Path.GetFullPath(path);
        }

        var directoryFile = PackageFileNames.GetDirectoryFile(path);
        return File.Exists(directoryFile) ? Path.GetFullPath(directoryFile) : throw CreateMissingError(path);
    }

    /// <summary>Opens the packages around a file, which stay open until the returned context closes.</summary>
    /// <param name="packagePaths">Package paths from <see cref="Parse"/>, each inside of the package before.</param>
    /// <param name="filePath">Path in the last package, also without <c>_c</c> at the end.</param>
    /// <param name="job">Job that reads the packages.</param>
    /// <returns>Context of the file.</returns>
    /// <exception cref="FileNotFoundException">A package doesn't contain the next one, or the file.</exception>
    private static async Task<VrfGuiContext> OpenPackagesAsync(List<string> packagePaths, string filePath, Job job)
    {
        var context = new VrfGuiContext(packagePaths[0], null);

        try
        {
            Log.Info(nameof(LinkedFile), $"Opening {VrfGuiContext.GetDisplayPath(context.FileName)}");

            await job.RunLong(() =>
            {
                context.OpenPackage();
                context.MountGameAndSearchPaths(job.Token);
            });

            for (var depth = 1; depth < packagePaths.Count; depth++)
            {
                var nestedEntry = context.CurrentPackage!.FindEntry(packagePaths[depth]) ?? throw NotInPackage(packagePaths[depth], context);

                context = OpenChild(nestedEntry, context);

                // Without a result, which a cancelled job would dispose although the context owns the package
                await job.RunLong(() =>
                {
                    context.OpenPackage();
                });
            }

            var entry = context.CurrentPackage!.FindEntry(filePath)
                ?? context.CurrentPackage.FindEntry(filePath + GameFileLoader.CompiledFileSuffix)
                ?? throw NotInPackage(filePath, context);

            context = OpenChild(entry, context);
            Log.Info(nameof(LinkedFile), $"Opening {context.FileName}");

            return context;
        }
        catch
        {
            context.Dispose();
            throw;
        }
    }

    /// <summary>Creates the context of an entry, and lets the package close with that context.</summary>
    private static VrfGuiContext OpenChild(PackageEntry entry, VrfGuiContext packageContext)
    {
        var context = new VrfGuiContext(entry, packageContext);
        packageContext.Dispose();
        return context;
    }

    /// <summary>Creates the error for a missing file on disk.</summary>
    /// <param name="path">Path of the file, as the user or the link gave it.</param>
    public static FileNotFoundException CreateMissingError(string path) => new($"File '{path}' does not exist.");

    private static FileNotFoundException NotInPackage(string path, VrfGuiContext packageContext)
        => new($"File '{path}' does not exist in package '{packageContext.FileName}'.");
}
