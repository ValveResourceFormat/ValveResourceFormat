#if DEBUG
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.IO;
using System.IO.Enumeration;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ValvePak;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.App.PackageBrowser;
using ValveResourceFormat.IO;

namespace ValveResourceFormat.App.Mcp;

/// <summary>Tool that lists the files of a package.</summary>
internal sealed class PackageTools(Application app, TabFinder tabFinder)
{
    [Tool("List the files of a package tab or of a .vpk on disk, sorted by path, with sizes in bytes. open_file takes '<package>:<path>', or 'open_path' for a file that has one.")]
    private async Task<object> ListPackage(
        [Description("Tab of a package or of a file in one. Defaults to the active tab.")] int? tab = null,
        [Description("Absolute path of a .vpk on disk to read instead of a tab.")] string? package = null,
        [Description("Only files under this folder, such as models/heroes.")] string folder = "",
        [Description("Include files in subfolders. If false, 'folders' gives the file count of each subfolder instead.")] bool recursive = true,
        [Description("Case insensitive wildcard with * and ?, such as *.vmdl_c. Matches the file name, or the whole path if it contains a /.")] string? pattern = null,
        [Description("Files to skip, from 'next_offset'.")][Range(0, int.MaxValue)] int offset = 0,
        [Description("Maximum files.")][Range(1, int.MaxValue)] int limit = 100,
        CancellationToken cancellationToken = default)
    {
        object List(Package entries, string link) => ListEntries(entries, link, folder, recursive, pattern, offset, limit);

        if (package != null)
        {
            using var onDisk = OpenOnDisk(package);
            return List(onDisk, VpkLink.Create([Path.GetFullPath(package)]));
        }

        var found = await app.OnUi(() => tabFinder.Find(tab), cancellationToken).ConfigureAwait(false);
        VrfGuiContext? reader = null;

        try
        {
            var context = await tabFinder.WaitForLoad(found, () =>
            {
                var context = FindPackage(found);

                // Keeps the package open when the tab closes meanwhile
                reader = new VrfGuiContext(context.FileName, context);
                return context;
            }, cancellationToken).ConfigureAwait(false);

            return List(context.CurrentPackage!, context.GetVpkLink());
        }
        finally
        {
            // Also after a cancel, when the callback may still run
            app.UiQueue.Post(() => reader?.Dispose());
        }
    }

    /// <exception cref="ToolException">The file is no package, or a damaged one.</exception>
    private static Package OpenOnDisk(string path)
    {
        try
        {
            return Package.Open(path);
        }
        catch (Exception e) when (e is InvalidDataException or FormatException or NotSupportedException)
        {
            throw new ToolException($"'{path}' can't be read as a package: {e.Message}");
        }
    }

    /// <summary>Gets the context of the package that a loaded tab shows, or that contains the file of the tab.</summary>
    private VrfGuiContext FindPackage(Tab tab)
    {
        var context = tab.Viewer is PackageViewer ? tab.Context : tab.Context?.ParentGuiContext;

        if (context?.CurrentPackage == null)
        {
            throw new ToolException($"Tab {tabFinder.IdOf(tab)} '{tab.Title}' is not a package or a file in one. Pass 'package' to read a .vpk on disk.");
        }

        return context;
    }

    private static object ListEntries(Package package, string link, string folder, bool recursive, string? pattern, int offset, int limit)
    {
        var trimmed = folder.Replace('\\', '/').Trim('/');
        var matchesPath = pattern != null && pattern.Contains('/', StringComparison.Ordinal);
        var matches = new List<(string Path, PackageEntry Entry)>();
        var folders = new SortedDictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        foreach (var (_, entries) in package.Entries ?? [])
        {
            foreach (var entry in entries)
            {
                var below = DirectoryBelow(entry, trimmed);

                if (below == null)
                {
                    continue;
                }

                if (!recursive && below.Length > 0)
                {
                    var slash = below.IndexOf('/', StringComparison.Ordinal);
                    var subfolder = slash < 0 ? below : below[..slash];
                    folders[subfolder] = folders.GetValueOrDefault(subfolder) + 1;
                    continue;
                }

                var path = entry.GetFullPath();

                if (pattern != null)
                {
                    var name = matchesPath ? path : entry.GetFileName();

                    if (!FileSystemName.MatchesSimpleExpression(pattern, name))
                    {
                        continue;
                    }
                }

                matches.Add((path, entry));
            }
        }

        matches.Sort(static (a, b) => string.Compare(a.Path, b.Path, StringComparison.OrdinalIgnoreCase));

        // Null unless escaping changes the path, because otherwise it is the package link followed by the path
        string? OpenPath(string path)
        {
            var escaped = VpkLink.EscapePath(path);
            return escaped == path ? null : $"{link}:{escaped}";
        }

        return new
        {
            Package = link,
            Total = matches.Count,
            Files = matches.Skip(offset).Take(limit).Select(match => new { match.Path, Size = match.Entry.TotalLength, OpenPath = OpenPath(match.Path) }).ToList(),
            NextOffset = limit < matches.Count - offset ? offset + limit : (int?)null,
            Folders = folders,
        };
    }

    /// <summary>
    /// The directory of an entry relative to <paramref name="folder"/>, empty when it is directly in it,
    /// or null when it is outside it.
    /// </summary>
    private static string? DirectoryBelow(PackageEntry entry, string folder)
    {
        // Files at the root have a blank directory
        var directory = string.IsNullOrWhiteSpace(entry.DirectoryName) ? string.Empty : entry.DirectoryName;

        if (folder.Length == 0)
        {
            return directory;
        }

        if (directory.Equals(folder, StringComparison.OrdinalIgnoreCase))
        {
            return string.Empty;
        }

        var inSubfolder = directory.Length > folder.Length
            && directory[folder.Length] == '/'
            && directory.StartsWith(folder, StringComparison.OrdinalIgnoreCase);

        if (inSubfolder)
        {
            return directory[(folder.Length + 1)..];
        }

        return null;
    }
}
#endif
