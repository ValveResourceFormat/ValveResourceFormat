using System.IO;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.App.Main;

/// <summary>Row in a <see cref="ReferenceTree"/>. A class, because a file can name the same path twice.</summary>
/// <param name="text">Name of a folder, or whole path of a file.</param>
/// <param name="isFolder">Whether the row is a folder.</param>
internal sealed class ReferenceItem(string text, bool isFolder)
{
    public string Text { get; } = text;

    public bool IsFolder { get; } = isFolder;

    public Icon Icon { get; } = isFolder ? AppIcons.Icons["Folder"] : AppIcons.ForExtension(Path.GetExtension(text.AsSpan()).TrimStart('.'));

    /// <summary>Files of a folder. Empty for a file.</summary>
    public List<ReferenceItem> Files { get; } = [];
}
