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

    /// <summary>Sets <see cref="SortedItems"/> of the folder and all folders inside. Slow for a large package, so call in the background.</summary>
    public void Sort()
    {
        var folders = Folders.Values.OrderBy(static folder => folder.Name, StringComparer.Ordinal);
        var files = Files.OrderBy(static file => file.GetFileName(), StringComparer.Ordinal);

        SortedItems = [.. folders.Select(static folder => new PackageItem(folder)), .. files.Select(static file => new PackageItem(file))];

        foreach (var folder in Folders.Values)
        {
            folder.Sort();
        }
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
            }

            folder = subfolder;
        }

        return folder;
    }

    /// <summary>Adds a file and the missing folders of the path to this folder, which must be the top folder.</summary>
    public void AddFile(PackageEntry file)
    {
        var fileFolder = AddFolder(file.GetDirectoryPath());
        fileFolder.Files.Add(file);

        for (var folder = fileFolder; folder != null; folder = folder.Parent)
        {
            folder.TotalSize += file.TotalLength;
        }
    }

    /// <summary>Lists the files in this folder and all folders inside.</summary>
    public IEnumerable<PackageEntry> EnumerateFiles()
    {
        foreach (var file in Files)
        {
            yield return file;
        }

        foreach (var folder in Folders.Values)
        {
            foreach (var file in folder.EnumerateFiles())
            {
                yield return file;
            }
        }
    }

    /// <summary>Finds the folder of a file that is somewhere in this one, which must be the top folder.</summary>
    public PackageFolder FindFolder(PackageEntry file)
    {
        var directory = file.GetDirectoryPath().AsSpan();
        var folder = this;

        if (directory.Length == 0)
        {
            return folder;
        }

        foreach (var name in directory.Split(Package.DirectorySeparatorChar))
        {
            folder = folder.Folders.GetAlternateLookup<ReadOnlySpan<char>>()[directory[name]];
        }

        return folder;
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
