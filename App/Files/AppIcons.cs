using System.IO;
using System.Threading;
using Source2Viewer.UI.Drawing;

namespace Source2Viewer.Files;

/// <summary>Icons of the app, from the SVG files inside of the executable.</summary>
internal static class AppIcons
{
    /// <summary>Icons from <see cref="Create"/>, in the order of their properties.</summary>
    private static readonly List<Icon> All = [];

    public static Icon Logo { get; } = Create("Logo");

    public static Icon Discord { get; } = Create("Discord", hasOneColor: true);

    /// <summary>Starts parsing the icons on a background thread, so that they are ready for the first frame.</summary>
    public static void StartParsing()
    {
        // Don't use a task, which would hide a missing or broken file from the error box
        ThreadPool.QueueUserWorkItem(static _ => Parse());
    }

    private static void Parse()
    {
        foreach (var icon in All)
        {
            icon.Parse();
        }
    }

    /// <summary>Creates an icon from the file of that name. A second file with <c>_light</c> in the name is for the light theme.</summary>
    private static Icon Create(string name, bool hasOneColor = false)
    {
        var assembly = typeof(AppIcons).Assembly;
        var file = $"Source2Viewer.Icons.{name}.svg";
        var lightFile = $"Source2Viewer.Icons.{name}_light.svg";
        var hasLightFile = assembly.GetManifestResourceInfo(lightFile) != null;

        var icon = new Icon(() => Open(file), hasLightFile ? () => Open(lightFile) : null, hasOneColor);
        All.Add(icon);
        return icon;

        Stream Open(string resource) => assembly.GetManifestResourceStream(resource) ?? throw new FileNotFoundException(resource);
    }
}
