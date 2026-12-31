using System.IO;
using System.Linq;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.IO;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.App.Welcome;

/// <summary>Files of a setting in the <see cref="Explorer"/>, with the last one of the setting at the top.</summary>
/// <param name="text">Text of the row above the files.</param>
/// <param name="icon">Icon of the row above the files.</param>
internal sealed class ExplorerFileList(string text, Icon icon) : ExplorerFolder(text, icon, [])
{
    /// <summary>Value of the setting that <see cref="ExplorerFolder.Items"/> shows.</summary>
    public IReadOnlyList<string> Paths { get; private set; } = [];

    /// <summary>Replaces the files. A path that was in the list keeps the item.</summary>
    /// <param name="paths">Paths on disk and <c>vpk:</c> links, the newest last.</param>
    /// <param name="games">Games that the scan has found so far.</param>
    public void SetPaths(IReadOnlyList<string> paths, IReadOnlyList<ExplorerGame> games)
    {
        List<ExplorerItem> oldItems = [.. Items];
        var items = new List<ExplorerItem>(paths.Count);

        foreach (var path in paths.Reverse())
        {
            var item = oldItems.Find(item => item.FullPath == path)
                ?? new ExplorerItem(path, AppIcons.Icons["File"]) { FullPath = path, IsPath = true };

            items.Add(item);

            // A path that is listed twice needs two items
            oldItems.Remove(item);
        }

        Paths = paths;
        Items = [.. items];
        UpdateItems(games);
    }

    /// <summary>Updates texts and icons with the games and workshop items that are known by now.</summary>
    /// <param name="games">Games that the scan has found so far.</param>
    public void UpdateItems(IReadOnlyList<ExplorerGame> games)
    {
        foreach (var item in Items)
        {
            UpdateItem(item, games);
        }
    }

    private static void UpdateItem(ExplorerItem item, IReadOnlyList<ExplorerGame> games)
    {
        var (pathOnDisk, entryPath) = LinkedFile.Split(item.FullPath!);
        var text = pathOnDisk.Replace(Path.DirectorySeparatorChar, '/');
        var isPackage = entryPath == null && PackagePath.IsPackage(text);

        if (FindWorkshopItem(item.FullPath!, games) is { } workshopItem)
        {
            text = $"{text} {workshopItem.Text}";
            item.Icon = workshopItem.Icon;
        }
        else if (isPackage)
        {
            item.Icon = AppIcons.ForPackage(text);
        }
        else
        {
            item.Icon = AppIcons.ForExtension(Path.GetExtension(entryPath ?? text).TrimStart('.'));
        }

        if (GameFolderLocator.FindSteamGameContainingPath(pathOnDisk, InstalledSteamGames.Games) is { } game)
        {
            // The folder of the game ends with a separator, which the path can lack
            var start = Math.Min(game.GamePath.Length, text.Length);
            text = $"[{game.AppName}] {text[start..]}";
            item.IconAppID = isPackage ? game.AppID : null;
        }

        item.Text = entryPath == null ? text : $"{text}:{entryPath}";
    }

    /// <summary>Finds a workshop item with exactly this path, or returns null.</summary>
    private static ExplorerItem? FindWorkshopItem(string path, IReadOnlyList<ExplorerGame> games)
    {
        foreach (var game in games)
        {
            if (Array.Find(game.WorkshopItems, item => item.FullPath == path) is { } item)
            {
                return item;
            }
        }

        return null;
    }
}
