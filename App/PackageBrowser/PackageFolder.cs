using System.Diagnostics;
using System.Linq;
using ValvePak;

namespace ValveResourceFormat.App.PackageBrowser;

/// <summary>Folder of a package, made from the paths of the files.</summary>
[DebuggerDisplay("{Name,nq}")]
internal sealed class PackageFolder(string name, PackageFolder? parent)
{
    /// <summary>
    /// Folder name.
    /// </summary>
    public string Name { get; } = name;

    /// <summary>
    /// Summed up size of all the files in this folder (recursively).
    /// </summary>
    public long TotalSize { get; private set; }

    /// <summary>
    /// Parent folder.
    /// </summary>
    public PackageFolder? Parent { get; } = parent;

    /// <summary>
    /// Whether this is the top folder of the recovered files, which are not part of the package.
    /// </summary>
    public bool HoldsRecoveredFiles { get; init; }

    /// <summary>
    /// Whether this is the top folder of the package.
    /// </summary>
    public bool IsPackage => Parent == null && !HoldsRecoveredFiles;

    /// <summary>
    /// Folders in this folder.
    /// </summary>
    public Dictionary<string, PackageFolder> Folders { get; } = [];

    /// <summary>
    /// Files in this folder.
    /// </summary>
    public List<PackageEntry> Files { get; } = [];

    /// <summary>
    /// Folders and then files in this folder, both in the order of the character codes. Empty until <see cref="Sort"/>.
    /// </summary>
    public PackageItem[] SortedItems { get; private set; } = [];

    /// <summary>Whether folders or files were added or removed since the last <see cref="Sort"/>.</summary>
    private bool HasChanged;

    /// <summary>Sets <see cref="SortedItems"/> of the folder and all folders inside that have changed. Slow for many files, so call in the background.</summary>
    public void Sort()
    {
        if (HasChanged)
        {
            SortItems();
            HasChanged = false;
        }

        foreach (var folder in Folders.Values)
        {
            folder.Sort();
        }
    }

    /// <summary>Replaces <see cref="SortedItems"/> of this folder only. A job can still go through the old array.</summary>
    private void SortItems()
    {
        var folders = Folders.Values.OrderBy(static folder => folder.Name, StringComparer.Ordinal);
        var files = Files.OrderBy(static file => file.GetFileName(), StringComparer.Ordinal);

        SortedItems = [.. folders.Select(static folder => new PackageItem(folder)), .. files.Select(static file => new PackageItem(file))];
    }

    /// <summary>Finds a folder, or creates the missing folders of the path and shows them in <see cref="SortedItems"/>. Call on the top folder, after <see cref="Sort"/>.</summary>
    /// <param name="directory">Path of the folder in the package.</param>
    public PackageFolder CreateFolder(string directory)
    {
        var created = AddFolder(directory);
        Sort();
        return created;
    }

    /// <summary>Finds a folder in this one, which must be the top folder. Adds the missing folders of the path.</summary>
    /// <param name="directory">Path of the folder, or an empty one for the top folder.</param>
    private PackageFolder AddFolder(ReadOnlySpan<char> directory)
    {
        var folder = this;

        if (directory.IsEmpty)
        {
            return folder;
        }

        foreach (var range in directory.Split(Package.DirectorySeparatorChar))
        {
            var name = directory[range];

            if (!folder.Folders.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(name, out var subfolder))
            {
                subfolder = new PackageFolder(name.ToString(), folder);
                folder.Folders.Add(subfolder.Name, subfolder);
                folder.HasChanged = true;
            }

            folder = subfolder;
        }

        return folder;
    }

    /// <summary>Adds a file and the missing folders of the path to this folder, which must be the top folder.</summary>
    public void AddFile(PackageEntry file)
    {
        var folder = AddFolder(file.GetDirectoryPath());
        folder.Files.Add(file);
        folder.AddSize(file.TotalLength);
        folder.HasChanged = true;
    }

    /// <summary>Changes <see cref="TotalSize"/> of the folder and all folders around.</summary>
    private void AddSize(long size)
    {
        for (var folder = this; folder != null; folder = folder.Parent)
        {
            folder.TotalSize += size;
        }
    }

    /// <summary>
    /// Removes and adds files, and sorts the folders that have changed. Call on the top folder, after <see cref="Sort"/>.
    /// Slow for many files, so call in the background, while a cover keeps the user from the folders.
    /// </summary>
    /// <param name="removed">Files of the package, which are in the folders of their paths.</param>
    /// <param name="added">Files that are not in a folder yet.</param>
    public void ChangeFiles(HashSet<PackageEntry> removed, List<PackageEntry> added)
    {
        var folders = new HashSet<PackageFolder>();

        foreach (var file in removed)
        {
            var folder = AddFolder(file.GetDirectoryPath());
            folder.AddSize(-file.TotalLength);
            folders.Add(folder);
        }

        // Once for each folder, because each call goes through all files
        foreach (var folder in folders)
        {
            folder.Files.RemoveAll(removed.Contains);
            folder.HasChanged = true;
        }

        foreach (var file in added)
        {
            AddFile(file);
        }

        Sort();
    }

    /// <summary>Lists the files of the folder and all folders inside, after <see cref="Sort"/>. Each folder comes after the ones inside.</summary>
    /// <remarks>Any thread can call this, because only <see cref="SortedItems"/> is read, whose array never changes.</remarks>
    public IEnumerable<PackageEntry> EnumerateFiles()
    {
        foreach (var item in SortedItems)
        {
            if (item.File != null)
            {
                yield return item.File;
                continue;
            }

            foreach (var file in item.Folder!.EnumerateFiles())
            {
                yield return file;
            }
        }
    }

    /// <summary>Finds the folder that contains a file, or returns null. Call on the top folder. Another file with the same path doesn't count.</summary>
    public PackageFolder? FindFolder(PackageEntry file)
    {
        var directory = file.GetDirectoryPath().AsSpan();
        var folder = this;

        if (directory.Length > 0)
        {
            foreach (var name in directory.Split(Package.DirectorySeparatorChar))
            {
                if (!folder.Folders.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(directory[name], out var subfolder))
                {
                    return null;
                }

                folder = subfolder;
            }
        }

        return folder.Files.Contains(file) ? folder : null;
    }

    /// <summary>Follows a path from this folder as far as there are folders. Separators at both ends don't matter.</summary>
    /// <param name="path">Path with any separators.</param>
    /// <returns>Last folder that exists, and the file in there that the path goes on with, or null.</returns>
    public (PackageFolder Folder, PackageEntry? File) FindDeepest(string path)
    {
        var folder = this;
        var trimmed = path.Replace('\\', Package.DirectorySeparatorChar).Trim(Package.DirectorySeparatorChar);
        var names = trimmed.Split(Package.DirectorySeparatorChar);

        foreach (var name in names)
        {
            if (!folder.Folders.TryGetValue(name, out var subfolder))
            {
                return (folder, folder.Files.Find(file => file.GetFileName() == name));
            }

            folder = subfolder;
        }

        return (folder, null);
    }

    /// <summary>Gets the path in the package, without a separator at the end. Empty for the top folder.</summary>
    public string GetPath()
    {
        var names = new Stack<string>();

        for (var folder = this; folder.Parent != null; folder = folder.Parent)
        {
            names.Push(folder.Name);
        }

        return string.Join(Package.DirectorySeparatorChar, names);
    }
}
