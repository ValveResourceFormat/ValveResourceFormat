using ValveResourceFormat.App.Files;

namespace ValveResourceFormat.App.Welcome;

/// <summary>Installed game in the <see cref="Explorer"/>, with the packages and then the workshop items below.</summary>
internal sealed class ExplorerGame : ExplorerFolder
{
    /// <summary>Id of the game on Steam.</summary>
    public int AppID { get; }

    /// <summary>Workshop items, which <see cref="ExplorerFolder.Items"/> contains too.</summary>
    public ExplorerItem[] WorkshopItems { get; }

    public ExplorerGame(int appID, string text, string folder, ExplorerItem[] packages, ExplorerItem[] workshopItems)
        : base(text, AppIcons.Icons["Folder"], [.. packages, .. workshopItems])
    {
        AppID = appID;
        IconAppID = appID;
        FullPath = folder;
        IsPath = true;
        WorkshopItems = workshopItems;
    }
}
