using System.Collections.Concurrent;
using System.Globalization;
using System.IO;
using System.IO.Enumeration;
using System.Linq;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.IO;
using ValveResourceFormat.UI.Base;

namespace ValveResourceFormat.App.Welcome;

/// <summary>Search for the packages and workshop items of installed games.</summary>
internal static class GameScan
{
    private static readonly ReusedThreads Threads = new(nameof(GameScan), ThreadPriority.Normal, largestIdleCount: 0);

    /// <summary>Starts the search in the background, which begins once <see cref="InstalledSteamGames"/> are found. Any thread.</summary>
    /// <param name="token">Token that stops the search.</param>
    /// <returns>Each game with packages, as soon as the folder is done. Waiting for the next one throws the error that has ended the search.</returns>
    public static ChannelReader<ExplorerGame> Start(CancellationToken token = default)
    {
        var found = Channel.CreateUnbounded<ExplorerGame>();
        Threads.Run(() => Run(found.Writer, token));
        return found.Reader;
    }

    private static void Run(ChannelWriter<ExplorerGame> found, CancellationToken token)
    {
        try
        {
            var installedGames = InstalledSteamGames.FindAsync().GetAwaiter().GetResult();
            ScanGames(installedGames, found, token);
            found.Complete();
        }
        catch (Exception e)
        {
            found.Complete(e);
        }
    }

    /// <summary>Searches the folders of several games at the same time. The first error ends the search.</summary>
    private static void ScanGames(List<GameFolderLocator.SteamLibraryGameInfo> installedGames, ChannelWriter<ExplorerGame> found, CancellationToken token)
    {
        var games = installedGames
            // Ignore Apex Legends, Titanfall, Titanfall 2 because Respawn has customized VPK format and VRF can't open it
            .Where(static game => game.AppID is not (1237970 or 1454890 or 1172470))
            .DistinctBy(static game => game.GamePath, StringComparer.OrdinalIgnoreCase);

        var options = new ParallelOptions
        {
            CancellationToken = token,

            // The calling thread is one of them, so a slow drive never blocks the whole thread pool
            MaxDegreeOfParallelism = Environment.ProcessorCount,
        };

        // Without buffering, a game never waits behind a slow one
        Parallel.ForEach(Partitioner.Create(games, EnumerablePartitionerOptions.NoBuffering), options, game =>
        {
            if (ScanGame(game, token) is { } result)
            {
                found.TryWrite(result);
            }
        });
    }

    /// <summary>Finds the files of a game, or returns null for a game without packages.</summary>
    private static ExplorerGame? ScanGame(GameFolderLocator.SteamLibraryGameInfo game, CancellationToken token)
    {
        List<ExplorerItem> packages = [];
        List<ExplorerItem> shaders = [];
        List<ExplorerItem> maps = [];

        foreach (var path in FindPackages(game.GamePath, token))
        {
            var name = path[game.GamePath.Length..].Replace(Path.DirectorySeparatorChar, '/');

            if (name.EndsWith("_bakeresourcecache.vpk", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var item = new ExplorerItem(name, AppIcons.ForPackage(name)) { FullPath = path, IsPath = true };

            if (PackagePath.HasShaders(name))
            {
                shaders.Add(item);
            }
            else if (PackagePath.IsMap(name))
            {
                maps.Add(item);
            }
            else
            {
                packages.Add(item);
            }
        }

        if (packages.Count + shaders.Count + maps.Count == 0)
        {
            return null;
        }

        var text = string.Create(CultureInfo.InvariantCulture, $"[{game.AppID}] {game.AppName} - {game.GamePath.Replace(Path.DirectorySeparatorChar, '/')}");
        ExplorerItem[] files = [.. Sort(packages), .. Sort(shaders), .. Sort(maps)];
        ExplorerItem[] workshopItems = [.. Sort(FindWorkshopItems(game, token))];
        return new ExplorerGame(game.AppID, text, game.GamePath, files, workshopItems);
    }

    private static IEnumerable<ExplorerItem> Sort(List<ExplorerItem> items) => items.OrderBy(static item => item.Text, StringComparer.OrdinalIgnoreCase);

    /// <summary>Finds all packages in the folder of a game, without the numbered parts of a package.</summary>
    private static FileSystemEnumerable<string> FindPackages(string gamePath, CancellationToken token)
    {
        var options = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            MaxRecursionDepth = 6,
            BufferSize = 65536,
        };

        return new FileSystemEnumerable<string>(gamePath, static (ref entry) => entry.ToSpecifiedFullPath(), options)
        {
            ShouldIncludePredicate = (ref entry) =>
            {
                token.ThrowIfCancellationRequested();
                return IsPackage(ref entry);
            },
        };
    }

    private static bool IsPackage(ref FileSystemEntry entry)
    {
        if (entry.IsDirectory)
        {
            return false;
        }

        if (!PackagePath.IsPackage(entry.FileName))
        {
            return false;
        }

        return !PackageFileNames.IsArchiveChunk(entry.ToFullPath());
    }

    /// <summary>Finds the installed workshop items of a game that have a package. An error leaves out the remaining ones.</summary>
    private static List<ExplorerItem> FindWorkshopItems(GameFolderLocator.SteamLibraryGameInfo game, CancellationToken token)
    {
        List<ExplorerItem> items = [];

        try
        {
            var appID = game.AppID.ToString(CultureInfo.InvariantCulture);
            var manifest = GameFolderLocator.ReadSteamKeyValues(Path.Join(game.SteamPath, "workshop", $"appworkshop_{appID}.acf"));

            if (manifest == null || GameFolderLocator.GetChild(manifest, "WorkshopItemsInstalled") is not { } installedItems)
            {
                return items;
            }

            foreach (var (itemID, _) in installedItems.Children)
            {
                token.ThrowIfCancellationRequested();

                var folder = Path.Join(game.SteamPath, "workshop", "content", appID, itemID);

                if (PackageFileNames.FindAddonPackage(folder, itemID) is not { } path)
                {
                    continue;
                }

                var text = $"[Workshop {itemID}]";

                if (ReadWorkshopTitle(folder) is { } title)
                {
                    text = $"{text} {title}";
                }

                items.Add(new ExplorerItem(text, AppIcons.Icons["FolderPlugin"]) { FullPath = path });
            }
        }
        catch (Exception) when (!token.IsCancellationRequested)
        {
            // The files belong to Steam, so any of them can be damaged
        }

        return items;
    }

    /// <summary>Reads the title of a workshop item, or returns null for an item without one.</summary>
    /// <param name="folder">Folder of the item.</param>
    private static string? ReadWorkshopTitle(string folder)
    {
        // Unlike in the files that Steam writes, a backslash is a plain character here
        var publishData = GameFolderLocator.ReadSteamKeyValues(Path.Join(folder, "publish_data.txt"), hasEscapeSequences: false);
        return publishData == null ? null : GameFolderLocator.GetChild(publishData, "title")?.ToString();
    }
}
