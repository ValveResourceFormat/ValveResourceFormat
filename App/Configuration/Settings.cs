using System.IO;
using Source2Viewer.UI.Base;

namespace Source2Viewer.Configuration;

/// <summary>The settings folder of tests and automation, which keeps their changes away from the user.</summary>
internal static class Settings
{
    /// <summary>The value of S2V_SETTINGS_FOLDER, or null when the settings of the user are used.</summary>
    public static readonly string? FolderOverride = Environment.GetEnvironmentVariable("S2V_SETTINGS_FOLDER");

    /// <summary>
    /// Whether to leave out a change to anything but the settings folder, because S2V_SETTINGS_FOLDER is set.
    /// The log and skipped.log in the settings folder say what would have been.
    /// </summary>
    /// <param name="change">The change that is left out, as an imperative phrase.</param>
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
            // The report of an error in this folder is copied too
            Log.Warn(nameof(Settings), $"Failed to write skipped.log: {e.Message}");
        }

        return true;
    }
}
