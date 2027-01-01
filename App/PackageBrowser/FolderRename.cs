using System.Linq;
using ValvePak;
using ValveResourceFormat.App.Files;

namespace ValveResourceFormat.App.PackageBrowser;

/// <summary>New name for a folder of an edited package. Call the methods in the background, while a cover keeps the user from the folders.</summary>
/// <param name="package">Package of the editor.</param>
/// <param name="root">Top folder of the package.</param>
/// <param name="folder">Folder to rename.</param>
/// <param name="newPath">New path, which is not normalized yet.</param>
internal sealed class FolderRename(EditedPackage package, PackageFolder root, PackageFolder folder, string newPath)
{
    private readonly string OldPath = folder.GetPath();

    /// <summary>Normalized new path. Empty when no folder can have the path.</summary>
    public string Path { get; } = Package.NormalizeDirectoryPath(newPath);

    /// <summary>Whether the folder or one inside had any files at the start. The package has no other folders.</summary>
    public bool HasFiles { get; } = folder.EnumerateFiles().Any();

    /// <summary>Checks that the files can move without replacing others. Nothing changes.</summary>
    /// <returns>Message for the user, or null when they can.</returns>
    public string? GetError()
    {
        if (!HasFiles)
        {
            return null;
        }

        if (GetPathError(folder, "renamed") is { } pathError)
        {
            return pathError;
        }

        var files = folder.EnumerateFiles().ToHashSet();
        var newPaths = new HashSet<string>(files.Count);

        foreach (var file in files)
        {
            var subfolder = file.GetDirectoryPath()[OldPath.Length..];

            // MoveFolder refuses an invalid path, with a message
            if (!Package.TryParseEntryPath($"{Path}{subfolder}{Package.DirectorySeparatorChar}{file.FileName}.{file.TypeName}", out var path))
            {
                continue;
            }

            if (package.Find(path) is { } existing && !files.Contains(existing))
            {
                return $"\"{existing.GetFullPath()}\" already exists.";
            }

            if (!newPaths.Add(path))
            {
                return $"\"{file.GetFullPath()}\" and another file in the folder would both be moved to \"{path}\".";
            }
        }

        return null;
    }

    /// <summary>Checks the files again, and renames the folder. Another folder with the new path gets the content.</summary>
    /// <returns>Message for the user when nothing has changed, or null.</returns>
    public string? Apply()
    {
        if (GetError() is { } error)
        {
            return error;
        }

        if (HasFiles)
        {
            try
            {
                package.MoveFolder(OldPath, Path);
            }
            catch (ArgumentException e)
            {
                return e.Message;
            }
        }

        root.MoveFolder(folder, Path);
        return null;
    }

    /// <summary>Whether the package finds the files of a folder by the path, which other tools can store with capital letters.</summary>
    public static bool IsNormalized(string path) => Package.NormalizeDirectoryPath(path) == path;

    /// <summary>Checks that the package finds the files of a folder. A folder without files has no path in the package.</summary>
    /// <param name="folder">Folder to change.</param>
    /// <param name="action">Refused action, such as "renamed".</param>
    /// <returns>Message for the user, or null.</returns>
    public static string? GetPathError(PackageFolder folder, string action)
    {
        var path = folder.GetPath();

        if (IsNormalized(path) || !folder.EnumerateFiles().Any())
        {
            return null;
        }

        return $"\"{path}\" cannot be {action} because its stored name is not normalized, such as having upper case letters.";
    }
}
