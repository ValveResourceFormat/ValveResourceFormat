using System.IO;
using System.Linq;
using System.Threading;
using ValvePak;

namespace ValveResourceFormat.App.Files;

/// <summary>Package of an editor, whose entries change while other threads read the package. The methods of this class take a lock.</summary>
internal sealed class EditedPackage : Package
{
    /// <summary>Lock for each change of <see cref="Package.Entries"/>, and for each access from a thread that doesn't change them.</summary>
    private readonly Lock EntriesLock = new();

    /// <summary>Creates a new package without any files.</summary>
    public EditedPackage()
    {
        OptimizeEntriesForBinarySearch();
    }

    /// <summary>Opens a package file.</summary>
    /// <param name="path">Path on disk.</param>
    public static EditedPackage Open(string path)
    {
        var package = new EditedPackage();

        try
        {
            package.Read(path);
            return package;
        }
        catch
        {
            package.Dispose();
            throw;
        }
    }

    /// <summary>Finds a file, or returns null.</summary>
    /// <param name="path">Path in the package.</param>
    public PackageEntry? Find(string path)
    {
        lock (EntriesLock)
        {
            return FindEntry(path);
        }
    }

    /// <summary>Lists the files that the package has now.</summary>
    public PackageEntry[] ListFiles()
    {
        lock (EntriesLock)
        {
            return Entries == null ? [] : [.. Entries.Values.SelectMany(static entries => entries)];
        }
    }

    /// <summary>Lists the files that the package has now with an extension.</summary>
    /// <param name="extension">Extension without a dot.</param>
    public PackageEntry[] ListFiles(string extension)
    {
        lock (EntriesLock)
        {
            return Entries != null && Entries.TryGetValue(extension, out var entries) ? [.. entries] : [];
        }
    }

    /// <summary>Gets the path and the <see cref="PackageEntry.TypeName"/> that a file has now.</summary>
    public (string Path, string TypeName) GetPathAndType(PackageEntry file)
    {
        lock (EntriesLock)
        {
            return (file.GetFullPath(), file.TypeName);
        }
    }

    /// <summary>Removes files. Goes through the files of each type only once, unlike <see cref="Package.RemoveFile"/>.</summary>
    /// <param name="files">Files to remove. Those that the package doesn't have any more are left out.</param>
    /// <returns>Files that were removed.</returns>
    public HashSet<PackageEntry> RemoveFiles(HashSet<PackageEntry> files)
    {
        var removed = new HashSet<PackageEntry>();
        var typeNames = files.Select(static file => file.TypeName).ToHashSet();

        foreach (var typeName in typeNames)
        {
            // Other threads can look up files between two types
            lock (EntriesLock)
            {
                if (!Entries!.TryGetValue(typeName, out var entries))
                {
                    continue;
                }

                removed.UnionWith(entries.Where(files.Contains));
                entries.RemoveAll(removed.Contains);

                if (entries.Count == 0)
                {
                    Entries.Remove(typeName);
                }
            }
        }

        return removed;
    }

    /// <summary>Gives a file another path, which no other file has.</summary>
    /// <exception cref="ArgumentException">The package can't store the path. Nothing has changed then.</exception>
    public void MoveFile(PackageEntry file, string newPath)
    {
        lock (EntriesLock)
        {
            RenameFile(file, newPath);
        }
    }

    /// <summary>Moves all files of a folder and the folders inside into another folder, which has none of their paths yet.</summary>
    /// <param name="path">Normalized path of the folder.</param>
    /// <param name="newPath">Normalized path of the other folder.</param>
    /// <exception cref="ArgumentException">The package can't store one of the new paths. Nothing has changed then.</exception>
    public void MoveFolder(string path, string newPath)
    {
        lock (EntriesLock)
        {
            RenameDirectory(path, newPath);
        }
    }

    /// <summary>Adds a file, and then removes the one that had the path. When this throws, the package has the same files as before.</summary>
    /// <param name="path">Path in the package.</param>
    /// <param name="content">Content of the file, which a package with chunk files writes to one at once.</param>
    /// <returns>Entry of the new file, and the removed one or null.</returns>
    /// <exception cref="IOException">The content could not be read or written. Don't add more files to a package with chunk files then.</exception>
    public (PackageEntry Added, PackageEntry? Replaced) ReplaceFile(string path, Stream content)
    {
        byte[]? data = null;

        // Nobody has to wait for the disk, except in a package with chunk files, where AddFile copies the stream
        if (!HasChunkFiles)
        {
            data = new byte[content.Length];
            content.ReadExactly(data);
        }

        lock (EntriesLock)
        {
            var replaced = FindEntry(path);
            var added = data == null ? AddFile(path, content, multiChunk: true) : AddFile(path, data);

            if (replaced != null)
            {
                RemoveFile(replaced);
            }

            return (added, replaced);
        }
    }
}
