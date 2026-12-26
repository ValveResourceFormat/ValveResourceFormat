using System.IO;
using Source2Viewer.UI.Base;

namespace Source2Viewer.Configuration;

/// <summary>Settings folder override that keeps tests and automation away from the files of the user.</summary>
internal static class Settings
{
    /// <summary>Value of S2V_SETTINGS_FOLDER, or null to use the settings of the user.</summary>
    public static readonly string? FolderOverride = Environment.GetEnvironmentVariable("S2V_SETTINGS_FOLDER");

    /// <summary>
    /// Tells the caller to skip a change outside of the settings folder while S2V_SETTINGS_FOLDER is set.
    /// Skipped changes are written to the log and to skipped.log in the settings folder.
    /// </summary>
    /// <param name="change">Description of the change, as an imperative phrase.</param>
    public static bool SkipOutsideChange(string change)
    {
        if (FolderOverride == null)
        {
            return false;
        }

        Log.Warn(nameof(Settings), $"Skipped, S2V_SETTINGS_FOLDER is set: {change}");

        try
        {
            Directory.CreateDirectory(FolderOverride);
            File.AppendAllText(Path.Join(FolderOverride, "skipped.log"), change + Environment.NewLine);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Don't throw, because copying the error report would end up here again
            Log.Warn(nameof(Settings), $"Failed to write skipped.log: {e.Message}");
        }

        return true;
    }
}
