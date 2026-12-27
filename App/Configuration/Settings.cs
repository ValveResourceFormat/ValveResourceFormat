using System.IO;
using ValveResourceFormat.IO;
using ValveResourceFormat.UI.Base;

namespace ValveResourceFormat.App.Configuration;

/// <summary>
/// Manages application settings.
/// </summary>
internal static class Settings
{
    private const int SettingsFileCurrentVersion = 18;

    /// <summary>
    /// Value of S2V_SETTINGS_FOLDER, or null to use the settings of the user.
    /// The variable keeps tests and automation away from the files of the user.
    /// </summary>
    public static readonly string? FolderOverride = Environment.GetEnvironmentVariable("S2V_SETTINGS_FOLDER");

    /// <summary>Folder of the settings file and other persistent application data.</summary>
    public static string SettingsFolder { get; } = FolderOverride ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Source2Viewer");

    /// <summary>Active settings, read from any thread.</summary>
    public static AppConfig Config { get; private set; } = new();

    /// <summary>
    /// Creates the settings folder, and reads <see cref="Config"/> from the settings file.
    /// All settings keep their defaults when there is no file, or when reading fails.
    /// </summary>
    public static void Load()
    {
        Directory.CreateDirectory(SettingsFolder);

        var config = ReadFile(Path.Combine(SettingsFolder, "settings.vdf")) ?? new AppConfig();
        var fileVersion = config._VERSION_DO_NOT_MODIFY;

        if (fileVersion is not (<= 0 or SettingsFileCurrentVersion))
        {
            Log.Info(nameof(Settings), $"Settings version changed: {fileVersion} -> {SettingsFileCurrentVersion}");
        }

        if (config.OpenDirectory.Length == 0)
        {
            var steamPath = Path.Join(GameFolderLocator.SteamPath, "steamapps", "common");

            if (Directory.Exists(steamPath))
            {
                config = config with { OpenDirectory = steamPath };
            }
        }

        Config = config with { _VERSION_DO_NOT_MODIFY = SettingsFileCurrentVersion };
    }

    /// <summary>Replaces <see cref="Config"/> with a changed copy. UI thread only.</summary>
    // TODO: Save the change to the settings file
    public static void Change(Func<AppConfig, AppConfig> change) => Config = change(Config);

    /// <summary>Reads the settings file, and logs any error.</summary>
    /// <returns>The settings with the version of the file, or null without a valid file.</returns>
    private static AppConfig? ReadFile(string path)
    {
        string text;

        try
        {
            if (!File.Exists(path))
            {
                return null;
            }

            using var stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream);
            text = reader.ReadToEnd();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Error(nameof(Settings), $"Failed to read '{path}', settings will not be saved.{Environment.NewLine}{e}");
            return null;
        }

        try
        {
            return SettingsFile.Read(text);
        }
        catch (Exception e)
        {
            Log.Error(nameof(Settings), $"Failed to parse '{path}', is it corrupted?{Environment.NewLine}{e}");
            return null;
        }
    }

    /// <summary>Whether S2V_SETTINGS_FOLDER is set, so that <see cref="SkipOutsideChange"/> skips every change.</summary>
    public static bool SkipsOutsideChanges => FolderOverride != null;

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
