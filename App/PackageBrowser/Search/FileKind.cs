using System.Linq;
using ValvePak;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.IO;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.App.PackageBrowser;

/// <summary>Kind of files with one or several extensions, for a filter.</summary>
/// <param name="name">Name to show.</param>
/// <param name="extensions">Extensions of the files that are not compiled. The first one has the icon.</param>
internal sealed class FileKind(string name, params string[] extensions)
{
    /// <summary>All kinds in the order of the filters.</summary>
    public static readonly FileKind[] All =
    [
        new("Models", "vmdl"),
        new("Materials", "vmat"),
        new("Textures", "vtex"),
        new("Sounds", "vsnd", "wav", "mp3"),
        new("Particles", "vpcf"),
        new("Images", "vsvg", "svg", "png", "jpg", "jpeg", "gif", "webp", "bmp", "avif", "apng"),
    ];

    /// <summary>Extensions of the files, also compiled.</summary>
    private readonly HashSet<string> Extensions = [.. extensions, .. extensions.Select(static extension => extension + GameFileLoader.CompiledFileSuffix)];

    public string Name => name;

    public Icon Icon => AppIcons.ForExtension(extensions[0]);

    public bool IsMatch(PackageEntry file) => Extensions.Contains(file.TypeName);
}
