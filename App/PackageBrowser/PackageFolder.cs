using System.Diagnostics;
using System.Linq;
using ValvePak;

namespace ValveResourceFormat.App.PackageBrowser;

/// <summary>Folder of a package, made from the paths of the files. Stays the same object when an editor renames the folder.</summary>
[DebuggerDisplay("{Name,nq}")]
internal sealed class PackageFolder(string name, PackageFolder? parent)
{
    /// <summary>
    /// Folder name.
    /// </summary>
    public string Name { get; private set; } = name;

    /// <summary>
    /// Summed up size of all the files in this folder (recursively).
    /// </summary>
    public long TotalSize { get; private set; }

    /// <summary>
    /// Parent folder, which a removed folder keeps.
    /// </summary>
    public PackageFolder? Parent { get; private set; } = parent;

    /// <summary>
    /// Whether this is the top folder of the recovered files, which are not part of the package.
    /// </summary>
    public bool HoldsRecoveredFiles { get; init; }

    /// <summary>
    /// Whether this is the top folder of the package.
    /// </summary>
    public bool IsPackage => Parent == null && !HoldsRecoveredFiles;

    /// <summary>Whether the folder or one around is no longer part of the package. UI thread only, as <see cref="Folders"/>.</summary>
    public bool IsRemoved => Parent != null && (Parent.Folders.GetValueOrDefault(Name) != this || Parent.IsRemoved);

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

    /// <summary>Takes this folder out of the parent.</summary>
    private void Detach()
    {
        Parent!.Folders.Remove(Name);
        Parent.AddSize(-TotalSize);
        Parent.HasChanged = true;
    }

    /// <summary>Removes folders, whose files are already removed. Call on the top folder, in the background as <see cref="ChangeFiles"/>.</summary>
    public void RemoveFolders(List<PackageFolder> folders)
    {
        foreach (var folder in folders)
        {
            folder.Detach();
        }

        Sort();
    }

    /// <summary>Moves a folder with everything inside, once the files have the new paths. Call on the top folder, in the background as <see cref="ChangeFiles"/>.</summary>
    /// <param name="folder">Folder to move. Counts as removed when the path has another folder, which then gets the content.</param>
    /// <param name="path">New path of the folder, which is normalized.</param>
    public void MoveFolder(PackageFolder folder, string path)
    {
        folder.MoveTo(path, this);
        Sort();
    }

    /// <summary>Moves the folder and the ones inside to the paths that the files have already.</summary>
    /// <param name="path">New path of the folder, which is normalized.</param>
    /// <param name="root">Top folder.</param>
    private void MoveTo(string path, PackageFolder root)
    {
        var target = root.FindFolder(path);

        if (target == null)
        {
            var nameStart = path.LastIndexOf(Package.DirectorySeparatorChar, StringComparison.Ordinal) + 1;
            Detach();
            Name = path[nameStart..];
            Parent = root.AddFolder(path.AsSpan(0, nameStart).TrimEnd(Package.DirectorySeparatorChar));
            Parent.Folders.Add(Name, this);
            Parent.AddSize(TotalSize);
            Parent.HasChanged = true;
            target = this;
        }

        // Names inside can have capital letters. Only a whole path normalizes a single space as the package does.
        foreach (var folder in Folders.Values.ToArray())
        {
            folder.MoveTo(Package.NormalizeDirectoryPath($"{path}{Package.DirectorySeparatorChar}{folder.Name}"), root);
        }

        // The names of the files can have changed too
        target.HasChanged = true;

        if (target != this)
        {
            target.Files.AddRange(Files);
            target.AddSize(TotalSize);
            Detach();
            Files.Clear();
            SortedItems = [];
        }
    }

    /// <summary>Moves a file to the folder of its new path. Call on the top folder.</summary>
    /// <param name="file">File with the new path.</param>
    /// <param name="folder">Folder that the file was in.</param>
    public void MoveFile(PackageEntry file, PackageFolder folder)
    {
        folder.Files.Remove(file);
        folder.AddSize(-file.TotalLength);
        folder.HasChanged = true;
        AddFile(file);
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
        var folder = FindFolder(file.GetDirectoryPath());
        return folder != null && folder.Files.Contains(file) ? folder : null;
    }

    /// <summary>Finds a folder by the exact path, or returns null. Call on the top folder.</summary>
    /// <param name="directory">Path of the folder, or an empty one for the top folder.</param>
    public PackageFolder? FindFolder(ReadOnlySpan<char> directory)
    {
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

        return folder;
    }

    /// <summary>Gets this folder, or the closest one around that is not <see cref="IsRemoved"/>.</summary>
    public PackageFolder FindClosest()
    {
        var folder = this;

        while (folder.IsRemoved)
        {
            folder = folder.Parent!;
        }

        return folder;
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

    /// <summary>Lists the folders from the top one down to this one.</summary>
    public List<PackageFolder> GetFolders()
    {
        var folders = new List<PackageFolder>();

        for (var folder = this; folder != null; folder = folder.Parent)
        {
            folders.Insert(0, folder);
        }

        return folders;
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
