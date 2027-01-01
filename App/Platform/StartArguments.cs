using System.IO;
using ValveResourceFormat.IO;

namespace ValveResourceFormat.App.Platform;

/// <summary>Arguments of a start, as a text for the app that runs already.</summary>
internal static class StartArguments
{
    /// <summary>Joins paths and links, with <c>\0</c> between them.</summary>
    public static string Join(string[] args) => string.Join('\0', Array.ConvertAll(args, GetFullPath));

    /// <summary>Splits a text from <see cref="Join"/>, without empty arguments.</summary>
    public static string[] Split(string text) => text.Split('\0', StringSplitOptions.RemoveEmptyEntries);

    /// <summary>Gets the full path of a file, also of a missing one, because the running app has another current folder. Keeps <c>vpk:</c> links and <c>steam:</c> paths.</summary>
    private static string GetFullPath(string arg)
    {
        var isFile = !VpkLink.IsVpkLink(arg) && !GameFolderLocator.IsSteamAppPath(arg) && !string.IsNullOrWhiteSpace(arg);
        return isFile ? Path.GetFullPath(arg) : arg;
    }
}
