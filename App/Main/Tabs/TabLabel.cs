using ValveResourceFormat.App.Files;
using ValveResourceFormat.IO;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.App.Main;

/// <summary>Texts and icon of a <see cref="Tab"/>.</summary>
/// <param name="Title">Text of the tab.</param>
/// <param name="Path">Path of the file with the packages around it, or name of the content.</param>
/// <param name="Icon">Icon of the file type or the content.</param>
internal sealed record TabLabel(string Title, string Path, Icon Icon)
{
    /// <summary>Steam app id of the installed game that contains the package, or null.</summary>
    public int? GameAppID { get; private init; }

    /// <summary>Title of the window while the tab is selected.</summary>
    public string WindowTitle { get; } = AppWindow.FormatTitle(Path);

    /// <summary>Title in the bottom panel while the tab is selected.</summary>
    public string PanelTitle { get; } = AppWindow.FormatPanelTitle(Path);

    /// <summary>Creates the label of a file, which depends on the installed games found so far.</summary>
    /// <param name="context">Context of the file, or of a path or link that is not resolved yet.</param>
    public static TabLabel ForFile(VrfGuiContext context)
    {
        var (pathOnDisk, entryPath) = LinkedFile.Split(context.FileName);
        var title = System.IO.Path.GetFileName(entryPath ?? pathOnDisk);
        var extension = System.IO.Path.GetExtension(title.AsSpan()).TrimStart('.');
        var icon = AppIcons.ForExtension(extension);
        int? gameAppID = null;

        if (PackagePath.IsPackage(title))
        {
            gameAppID = GameFolderLocator.FindSteamGameContainingPath(context.FileName, InstalledSteamGames.Games)?.AppID;
        }

        // A path with a separator at the end has no file name
        if (title.Length == 0)
        {
            title = context.FileName;
        }

        return new TabLabel(title, context.OpenedFromPath, icon) { GameAppID = gameAppID };
    }
}
