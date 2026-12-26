using System.IO;
using System.Threading;
using ValveResourceFormat.IO;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.App.Files;

/// <summary>Icons of the app, from the SVG files inside of the executable.</summary>
internal static class AppIcons
{
    private const string Folder = "ValveResourceFormat.App.Icons.";
    private const string AssetTypesFolder = Folder + "AssetTypes.";
    private const string LightSuffix = "_light.svg";

    /// <summary>Icons of the UI by file name.</summary>
    public static Dictionary<string, Icon> Icons { get; } = [];

    /// <summary>Icons of file types by extension, aliases included.</summary>
    private static readonly Dictionary<string, Icon> ExtensionIcons = new(StringComparer.OrdinalIgnoreCase);

    static AppIcons()
    {
        var assembly = typeof(AppIcons).Assembly;

        foreach (var file in assembly.GetManifestResourceNames())
        {
            if (!file.EndsWith(".svg", StringComparison.Ordinal) || file.EndsWith(LightSuffix, StringComparison.Ordinal))
            {
                continue;
            }

            var lightFile = string.Concat(file.AsSpan(0, file.Length - ".svg".Length), LightSuffix);
            var hasLightFile = assembly.GetManifestResourceInfo(lightFile) != null;
            var icon = new Icon(() => Open(file), hasLightFile ? () => Open(lightFile) : null);

            if (file.StartsWith(AssetTypesFolder, StringComparison.Ordinal))
            {
                ExtensionIcons.Add(file[AssetTypesFolder.Length..^".svg".Length], icon);
            }
            else
            {
                Icons.Add(file[Folder.Length..^".svg".Length], icon);
            }
        }

        using var reader = new StreamReader(Open(AssetTypesFolder + "aliases.txt"));

        while (reader.ReadLine() is { } line)
        {
            var space = line.IndexOf(' ', StringComparison.Ordinal);
            ExtensionIcons.Add(line[..space], ExtensionIcons[line[(space + 1)..]]);
        }
    }

    private static Stream Open(string file) => typeof(AppIcons).Assembly.GetManifestResourceStream(file) ?? throw new FileNotFoundException(file);

    /// <summary>Starts parsing all icons on a background thread, so that none appears late.</summary>
    public static void StartParsing()
    {
        // Don't use a task, which would hide a broken file from the error box
        ThreadPool.QueueUserWorkItem(static _ => Parse());
    }

    private static void Parse()
    {
        foreach (var icon in Icons.Values)
        {
            icon.Parse();
        }

        foreach (var icon in ExtensionIcons.Values)
        {
            icon.Parse();
        }
    }

    /// <summary>Gets the icon of a file type, whatever the case.</summary>
    /// <param name="extension">Extension without the dot, or empty for a file without one.</param>
    public static Icon ForExtension(ReadOnlySpan<char> extension)
    {
        if (extension.EndsWith(GameFileLoader.CompiledFileSuffix, StringComparison.OrdinalIgnoreCase))
        {
            extension = extension[..^GameFileLoader.CompiledFileSuffix.Length];
        }

        var lookup = ExtensionIcons.GetAlternateLookup<ReadOnlySpan<char>>();

        if (lookup.TryGetValue(extension, out var icon))
        {
            return icon;
        }

        if (extension.StartsWith('v') || extension.StartsWith('V'))
        {
            extension = extension[1..];
        }

        return lookup.TryGetValue(extension, out icon) ? icon : Icons["File"];
    }
}
