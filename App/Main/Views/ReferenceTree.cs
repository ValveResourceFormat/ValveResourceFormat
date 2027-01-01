using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.App.Main;

/// <summary>Files that another file names, below a row for the first folder of each path.</summary>
internal sealed class ReferenceTree : TreeRows<ReferenceItem>
{
    /// <param name="paths">Paths in the order of the rows. Folders are in the order of their first file, and all are open.</param>
    public ReferenceTree(IEnumerable<string> paths)
    {
        var folders = new Dictionary<string, ReferenceItem>();
        var topItems = new List<ReferenceItem>();

        foreach (var path in paths)
        {
            var file = new ReferenceItem(path, isFolder: false);
            var nameLength = path.IndexOf('/', StringComparison.Ordinal);

            if (nameLength <= 0)
            {
                topItems.Add(file);
                continue;
            }

            var name = path[..nameLength];

            if (!folders.TryGetValue(name, out var folder))
            {
                folder = new ReferenceItem(name, isFolder: true);
                folders.Add(name, folder);
                topItems.Add(folder);
                Open(folder);
            }

            folder.Files.Add(file);
        }

        SetTopItems(CollectionsMarshal.AsSpan(topItems));
    }

    protected override bool HasChildren(ReferenceItem item) => item.IsFolder;

    protected override ReadOnlySpan<ReferenceItem> GetChildren(ReferenceItem item) => CollectionsMarshal.AsSpan(item.Files);

    protected override void AppendItemText(ReferenceItem item, ref DefaultInterpolatedStringHandler text) => text.AppendLiteral(item.Text);

    protected override Icon GetItemIcon(ReferenceItem item) => item.Icon;

    protected override bool IsPath(ReferenceItem item) => !item.IsFolder;
}
