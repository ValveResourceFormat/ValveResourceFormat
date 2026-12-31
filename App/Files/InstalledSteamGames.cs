using System.Linq;
using System.Threading.Tasks;
using ValveResourceFormat.IO;
using ValveResourceFormat.UI.Base;

namespace ValveResourceFormat.App.Files;

/// <summary>
/// Installed Steam apps, found once in the background as the app starts.
/// </summary>
static class InstalledSteamGames
{
#pragma warning disable RS0030 // The search belongs to the whole app and logs the error
    private static readonly Task<List<GameFolderLocator.SteamLibraryGameInfo>> FindTask = Task.Run(Find);
#pragma warning restore RS0030

    /// <summary>
    /// Installed apps ordered by app id, or empty until <see cref="FindAsync"/> completes,
    /// so the UI never waits on reading Steam libraries from slow drives.
    /// </summary>
    public static IReadOnlyList<GameFolderLocator.SteamLibraryGameInfo> Games => FindTask.IsCompletedSuccessfully ? FindTask.Result : [];

    /// <summary>
    /// Starts finding the installed apps on first use, and completes when they are found.
    /// </summary>
    public static Task<List<GameFolderLocator.SteamLibraryGameInfo>> FindAsync() => FindTask;

    private static List<GameFolderLocator.SteamLibraryGameInfo> Find()
    {
        try
        {
            return GameFolderLocator.FindAllSteamGames().OrderBy(static game => game.AppID).ToList();
        }
        catch (Exception e)
        {
            Log.Error(nameof(InstalledSteamGames), e.ToString());
            throw;
        }
    }
}
