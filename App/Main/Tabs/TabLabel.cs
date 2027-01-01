using ValveResourceFormat.App.Files;
using ValveResourceFormat.IO;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.App.Main;

/// <summary>Texts and icon of a <see cref="Tab"/>.</summary>
/// <param name="Title">Text of the tab.</param>
/// <param name="Path">Path of the file with the packages around it, or null for a page of the app.</param>
/// <param name="Icon">Icon of the file type or the content.</param>
internal sealed record TabLabel(string Title, string? Path, Icon Icon)
{
    /// <summary>Installed game whose folder contains the file, or null.</summary>
    public GameFolderLocator.SteamLibraryGameInfo? Game { get; private init; }

    /// <summary>Steam app id of the <see cref="Game"/> that contains a package, or null for any other file.</summary>
    public int? GameAppID { get; private init; }

    /// <summary>Title of the window while the tab is selected.</summary>
    public string WindowTitle { get; init; } = AppWindow.FormatTitle(Path ?? Title);

    /// <summary>Title in the bottom panel while the tab is selected.</summary>
    public string PanelTitle { get; init; } = AppWindow.FormatPanelTitle(Path ?? Title);

    /// <summary>Creates the label of a file, which depends on the installed games found so far.</summary>
    /// <param name="context">Context of the file, or of a path or link that is not resolved yet.</param>
    public static TabLabel ForFile(VrfGuiContext context)
    {
        var (pathOnDisk, entryPath) = LinkedFile.Split(context.FileName);

        // The path inside of a link starts with the nested packages
        var filePath = entryPath?[(entryPath.LastIndexOf(':', StringComparison.Ordinal) + 1)..] ?? pathOnDisk;
        var title = System.IO.Path.GetFileName(filePath);
        var extension = System.IO.Path.GetExtension(title.AsSpan()).TrimStart('.');
        var icon = AppIcons.ForExtension(extension);
        var game = GameFolderLocator.FindSteamGameContainingPath(context.FileName, InstalledSteamGames.Games);
        var gameAppID = PackagePath.IsPackage(title) ? game?.AppID : null;

        // A path with a separator at the end has no file name
        if (title.Length == 0)
        {
            title = context.FileName;
        }

        return new TabLabel(title, context.OpenedFromPath, icon) { Game = game, GameAppID = gameAppID };
    }

    /// <summary>Creates the label of a tab that edits a package, without a game.</summary>
    /// <param name="context">Context of the package, with a name in place of the path for a new one.</param>
    /// <param name="sourceFolder">Folder on disk whose content goes into a new package, or null.</param>
    public static TabLabel ForEditor(VrfGuiContext context, string? sourceFolder = null)
    {
        var icon = AppIcons.ForExtension("vpk");

        if (!System.IO.Path.IsPathRooted(context.FileName))
        {
            return new TabLabel("New VPK", sourceFolder ?? "New VPK", icon);
        }

        return new TabLabel($"Editing {System.IO.Path.GetFileName(context.FileName)}", context.FileName, icon);
    }

    /// <summary>Creates the label for the same package with unsaved changes. The title of the window stays.</summary>
    public TabLabel MarkUnsaved() => this with { Title = $"{Title}*" };
}
