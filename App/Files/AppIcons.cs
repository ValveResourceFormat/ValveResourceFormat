using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ValveKeyValue;
using ValveResourceFormat.IO;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.App.Files;

/// <summary>Icons of the app, from the SVG files inside of the executable. Icons of installed games, from the files of Steam.</summary>
internal static class AppIcons
{
    private const string Folder = "ValveResourceFormat.App.Icons.";
    private const string AssetTypesFolder = Folder + "AssetTypes.";
    private const string LightSuffix = "_light.svg";

    /// <summary>Icons of the UI by file name.</summary>
    public static Dictionary<string, Icon> Icons { get; } = [];

    /// <summary>Icons of file types by extension, aliases included.</summary>
    public static Dictionary<string, Icon> ExtensionIcons { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Icons of games by app id. Null while an icon loads, and for a game without one.</summary>
    private static readonly Dictionary<int, Icon?> GameIcons = [];

    /// <summary>File names below <see cref="LibraryCache"/> by app id. Read once, because the list of Steam is large.</summary>
    private static readonly Lazy<Dictionary<int, string>> GameIconFiles = new(ReadGameIconFiles);

    /// <summary>Owner of the jobs that load <see cref="GameIcons"/>.</summary>
    private static readonly JobOwner Jobs = new();

    /// <summary>Folder in which Steam keeps the pictures of all games.</summary>
    private static string LibraryCache => Path.Join(GameFolderLocator.SteamPath, "appcache", "librarycache");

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
            Func<Stream>? openLight = hasLightFile ? () => Open(lightFile) : null;
            var icon = new Icon(() => Open(file), openLight);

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
        foreach (var icon in Icons.Values.Concat(ExtensionIcons.Values))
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

    /// <summary>Gets the icon of a package outside of a game, or of a game without an icon.</summary>
    /// <param name="path">Path with forward slashes, on disk or below the folder of the game.</param>
    public static Icon ForPackage(string path)
    {
        if (PackagePath.HasShaders(path))
        {
            return Icons["FolderShaders"];
        }

        return PackagePath.IsMap(path) ? Icons["FolderMap"] : ForExtension("vpk");
    }

    /// <summary>Gets the icon of an installed game, or null while the file loads and for a game without one. UI thread only.</summary>
    /// <param name="appID">Id of the game on Steam, or null for none. The first call for a game starts to load the file.</param>
    public static Icon? ForGame(int? appID)
    {
        if (appID is not { } id)
        {
            return null;
        }

        if (!GameIcons.TryGetValue(id, out var icon))
        {
            GameIcons.Add(id, null);
            StartLoading(id);
        }

        return icon;
    }

    // Separate from ForGame, which would allocate the captured variable in each call
    private static void StartLoading(int appID)
        => Jobs.Start("Load the icon of a game", async job => GameIcons[appID] = await job.RunLong(() => LoadGameIcon(appID)));

    private static Icon? LoadGameIcon(int appID)
    {
        try
        {
            if (!GameIconFiles.Value.TryGetValue(appID, out var fileName))
            {
                return null;
            }

            using var file = OpenShared(Path.Join(LibraryCache, appID.ToString(CultureInfo.InvariantCulture), fileName));
            return new Icon(file, cornerRadius: 0.2f);
        }
        catch (Exception)
        {
            // The files belong to Steam, so any of them can be missing or damaged
            return null;
        }
    }

    /// <summary>Reads the file names of the icons from the list of Steam, by app id.</summary>
    private static Dictionary<int, string> ReadGameIconFiles()
    {
        using var file = OpenShared(Path.Join(LibraryCache, "assetcache.vdf"));
        var assets = KVSerializer.Create(KVSerializationFormat.KeyValues1Binary).Deserialize(file);
        var files = new Dictionary<int, string>();

        // The keys seem to be enums. "0" has the apps, and "4f" is the icon of one.
        foreach (var (appID, app) in assets.Root["0"].Children)
        {
            if (app.TryGetValue("4f", out var fileName))
            {
                files.Add(int.Parse(appID, CultureInfo.InvariantCulture), (string)fileName);
            }
        }

        return files;
    }

    /// <summary>Opens a file that Steam may write or delete meanwhile.</summary>
    private static FileStream OpenShared(string path) => File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
}
