using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ValveResourceFormat.App.Platform;
using ValveResourceFormat.IO;
using ValveResourceFormat.UI.Base;

namespace ValveResourceFormat.App.Configuration;

/// <summary>Reads, changes and saves the settings file.</summary>
internal static class Settings
{
    private const int SettingsFileCurrentVersion = 18;
    private const int RecentFilesLimit = 20;

    /// <summary>Value of <see cref="AppConfig.WindowState"/> for a maximized window.</summary>
    private const int MaximizedWindowState = 2;

    /// <summary>
    /// Value of S2V_SETTINGS_FOLDER, or null to use the settings of the user.
    /// The variable keeps tests and automation away from the files of the user.
    /// </summary>
    public static readonly string? FolderOverride = Environment.GetEnvironmentVariable("S2V_SETTINGS_FOLDER");

    // Create makes the folder of a new user on Linux, whose path is empty otherwise
    private static string LocalData => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.Create);

    /// <summary>Folder of the settings file and other persistent application data.</summary>
    public static string SettingsFolder { get; } = FolderOverride ?? Path.Combine(LocalData, "Source2Viewer");

    private static readonly string SettingsFilePath = Path.Combine(SettingsFolder, "settings.vdf");

    /// <summary>
    /// Whether <see cref="SaveAsync"/> writes the file. False before <see cref="Load"/>, while an agent drives the app,
    /// and after a file that could not be read.
    /// </summary>
    private static bool CanSave;

    /// <summary>Whether <see cref="Load"/> found no settings, or only a damaged file. False for a file that could not be read.</summary>
    public static bool IsFirstStart { get; private set; }

    /// <summary>Changes that the settings file doesn't have yet, oldest first. UI thread only.</summary>
    private static readonly List<Func<AppConfig, AppConfig>> UnsavedChanges = [];

    /// <summary>Active settings, read from any thread.</summary>
    public static AppConfig Config { get; private set; } = new();

    public static Setting<int> AntiAliasingSamples { get; } = new(static config => config.AntiAliasingSamples, static (config, value) => config with { AntiAliasingSamples = value });

    public static Setting<float> FieldOfView { get; } = new(static config => config.FieldOfView, static (config, value) => config with { FieldOfView = value });

    public static Setting<float> ViewmodelFieldOfView { get; } = new(static config => config.ViewmodelFieldOfView, static (config, value) => config with { ViewmodelFieldOfView = value });

    public static Setting<int> MaxTextureSize { get; } = new(static config => config.MaxTextureSize, static (config, value) => config with { MaxTextureSize = value });

    public static Setting<float> MouseSensitivity { get; } = new(static config => config.MouseSensitivity, static (config, value) => config with { MouseSensitivity = value });

    public static Setting<int> ShadowResolution { get; } = new(static config => config.ShadowResolution, static (config, value) => config with { ShadowResolution = value });

    public static Setting<bool> Vsync { get; } = new(static config => config.Vsync != 0, static (config, value) => config with { Vsync = value ? 1 : 0 });

    public static Setting<bool> DisplayFps { get; } = new(static config => config.DisplayFps != 0, static (config, value) => config with { DisplayFps = value ? 1 : 0 });

    public static Setting<bool> SmoothCamera { get; } = new(static config => config.SmoothCameraEnabled, static (config, value) => config with { SmoothCameraEnabled = value });

    /// <summary>Whether the UI animates changes, or null to follow the setting of the system.</summary>
    public static Setting<bool?> SmoothTransitions { get; } = new(static config => config.SmoothTransitions, static (config, value) => config with { SmoothTransitions = value });

    /// <summary>Whether a package shows the selected file.</summary>
    public static Setting<bool> PreviewsFiles { get; } = new(
        static config => HasFlag(config, QuickPreviewFlags.Enabled),
        static (config, value) => SetFlag(config, QuickPreviewFlags.Enabled, value));

    /// <summary>Whether a previewed sound plays at once.</summary>
    public static Setting<bool> PlaysPreviewedSounds { get; } = new(
        static config => HasFlag(config, QuickPreviewFlags.AutoPlaySounds),
        static (config, value) => SetFlag(config, QuickPreviewFlags.AutoPlaySounds, value));

    public static Setting<float> Volume { get; } = new(static config => config.Volume, static (config, value) => config with { Volume = value });

    public static Setting<AppTheme> Theme { get; } = new(static config => config.Theme, static (config, value) => config with { Theme = value });

    public static Setting<int> TextViewerFontSize { get; } = new(static config => config.TextViewerFontSize, static (config, value) => config with { TextViewerFontSize = value });

    public static Setting<bool> OpensExplorerOnStart { get; } = new(static config => config.OpenExplorerOnStart != 0, static (config, value) => config with { OpenExplorerOnStart = value ? 1 : 0 });

    /// <summary>Whether the app checks for updates by itself. After each change, the next check is due at once.</summary>
    public static Setting<bool> ChecksForUpdates { get; } = new(
        static config => config.Update.CheckAutomatically,
        static (config, value) => config with { Update = config.Update with { CheckAutomatically = value, NextCheck = string.Empty } });

    public static Setting<UpdateChannel> UpdateChannel { get; } = new(static config => config.Update.Channel, static (config, value) => config with { Update = config.Update with { Channel = value } });

    private static bool HasFlag(AppConfig config, QuickPreviewFlags flag) => ((QuickPreviewFlags)config.QuickFilePreview & flag) != 0;

    private static AppConfig SetFlag(AppConfig config, QuickPreviewFlags flag, bool isSet)
    {
        // Drops unknown bits
        var flags = (QuickPreviewFlags)config.QuickFilePreview & (QuickPreviewFlags.Enabled | QuickPreviewFlags.AutoPlaySounds);
        flags = isSet ? flags | flag : flags & ~flag;
        return config with { QuickFilePreview = (int)flags };
    }

    /// <summary>
    /// Creates the settings folder, and reads <see cref="Config"/> from the settings file.
    /// All settings keep their defaults when there is no file, or when reading fails. A damaged file is renamed and replaced.
    /// Call before the UI thread starts.
    /// </summary>
    public static void Load()
    {
        Directory.CreateDirectory(SettingsFolder);

        CanSave = !Automation.IsEnabled;
        UnsavedChanges.Clear();

        // An app can't replace the file while another one reads
        RunLocked(LoadFile);
    }

    private static void LoadFile()
    {
        string? text = null;
        var isReadable = true;

        try
        {
            text = ReadText(SettingsFilePath);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // The file may only be locked by another process, so it must not be overwritten with defaults
            Log.Error(nameof(Settings), $"Failed to read '{SettingsFilePath}', settings will not be saved.{Environment.NewLine}{e}");
            CanSave = false;
            isReadable = false;
        }

        var config = text == null ? null : Parse(SettingsFilePath, text);
        var isDamaged = text != null && config == null;
        IsFirstStart = isReadable && config == null;
        var fileVersion = config?._VERSION_DO_NOT_MODIFY ?? 0;

        if (fileVersion is not (<= 0 or SettingsFileCurrentVersion))
        {
            Log.Info(nameof(Settings), $"Settings version changed: {fileVersion} -> {SettingsFileCurrentVersion}");
        }

        Config = (config ?? new AppConfig()) with { _VERSION_DO_NOT_MODIFY = SettingsFileCurrentVersion };
        SetOpenDirectory();
        Change(UpdateVersion);

        if (isDamaged && CanSave)
        {
            ReplaceDamagedFile();
        }
    }

    /// <summary>Lets the first file dialog start in the games of Steam.</summary>
    private static void SetOpenDirectory()
    {
        var steamPath = Path.Join(GameFolderLocator.SteamPath, "steamapps", "common");

        if (Config.OpenDirectory.Length > 0 || !Directory.Exists(steamPath))
        {
            return;
        }

        Change(config =>
        {
            // Another app can have saved a folder before this change reaches the file
            return config.OpenDirectory.Length > 0 ? config : config with { OpenDirectory = steamPath };
        });
    }

    /// <summary>Makes an update check due when another version of the app ran last.</summary>
    private static AppConfig UpdateVersion(AppConfig config)
    {
        if (config.Update.Version == AppInfo.ProductVersion)
        {
            return config;
        }

        return config with
        {
            Update = config.Update with
            {
                Version = AppInfo.ProductVersion,
                NextCheck = string.Empty,

                // Installing a build, whether through the updater or by hand, is choosing its channel
                Channel = AppInfo.BuildChannel,
            },
        };
    }

    private static void ReplaceDamagedFile()
    {
        try
        {
            RenameDamagedFile(SettingsFilePath);
            WriteFile(SettingsFilePath, Config);
            UnsavedChanges.Clear();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // The next save replaces the file
        }
    }

    /// <summary>Renames a file that can't be parsed, so that a new one doesn't overwrite the settings in there.</summary>
    private static void RenameDamagedFile(string path)
    {
        var seconds = DateTimeOffset.Now.ToUnixTimeSeconds();
        var renamedPath = Path.ChangeExtension(path, string.Create(CultureInfo.InvariantCulture, $".corrupted-{seconds}.txt"));

        File.Move(path, renamedPath);
        Log.Error(nameof(Settings), $"Corrupted '{Path.GetFileName(path)}' has been renamed to '{Path.GetFileName(renamedPath)}'.");
    }

    /// <summary>
    /// Replaces <see cref="Config"/> with a changed copy. The next save runs the change again on the settings file,
    /// which can have other values by then. UI thread only.
    /// </summary>
    /// <param name="change">Function that returns a changed copy of the settings.</param>
    /// <param name="replaced">Earlier change of the same value, which doesn't have to be saved any more, or null.</param>
    public static void Change(Func<AppConfig, AppConfig> change, Func<AppConfig, AppConfig>? replaced = null)
    {
        Config = change(Config);

        if (CanSave)
        {
            if (replaced != null)
            {
                UnsavedChanges.Remove(replaced);
            }

            UnsavedChanges.Add(change);
        }
    }

    /// <summary>Moves a file to the end of <see cref="AppConfig.RecentFiles"/>, and drops the oldest files beyond the limit.</summary>
    public static void TrackRecentFile(string path) => Change(config => config with
    {
        RecentFiles = [.. config.RecentFiles.Where(file => !IsSameFile(file, path)).Append(path).TakeLast(RecentFilesLimit)],
    });

    /// <summary>Whether two paths have the same full path, such as with "/" and "\". An empty path has none.</summary>
    private static bool IsSameFile(string file, string path) => !string.IsNullOrWhiteSpace(file) && Path.GetFullPath(file) == Path.GetFullPath(path);

    /// <summary>Removes a file from <see cref="AppConfig.RecentFiles"/>.</summary>
    public static void RemoveRecentFile(string path) => Change(config => config with
    {
        RecentFiles = [.. config.RecentFiles.Where(file => file != path)],
    });

    /// <summary>Empties <see cref="AppConfig.RecentFiles"/>, also of the files that another app has added.</summary>
    public static void ClearRecentFiles() => Change(static config => config with { RecentFiles = [] });

    /// <summary>Appends the paths on disk or <c>vpk:</c> links that <see cref="AppConfig.BookmarkedFiles"/> doesn't have yet.</summary>
    public static void AddBookmarks(params string[] paths) => Change(config => config with
    {
        BookmarkedFiles = AddMissing(config.BookmarkedFiles, paths),
    });

    /// <summary>Appends the paths that the list doesn't have yet. Another app can have saved the same ones.</summary>
    private static IReadOnlyList<string> AddMissing(IReadOnlyList<string> paths, params string[] added) => [.. paths, .. added.Except(paths)];

    /// <summary>Removes a path or link from <see cref="AppConfig.BookmarkedFiles"/>.</summary>
    public static void RemoveBookmark(string path) => Change(config => config with
    {
        BookmarkedFiles = [.. config.BookmarkedFiles.Where(file => file != path)],
    });

    /// <summary>Appends a file or folder to <see cref="AppConfig.GameSearchPaths"/>.</summary>
    /// <returns>False when the same text is in the list already.</returns>
    public static bool AddSearchPath(string path)
    {
        if (Config.GameSearchPaths.Contains(path))
        {
            return false;
        }

        Change(config => config with { GameSearchPaths = AddMissing(config.GameSearchPaths, path) });
        return true;
    }

    /// <summary>Removes the first path with this text from <see cref="AppConfig.GameSearchPaths"/>.</summary>
    public static void RemoveSearchPath(string path) => Change(config =>
    {
        List<string> paths = [.. config.GameSearchPaths];
        paths.Remove(path);
        return config with { GameSearchPaths = paths };
    });

    /// <summary>Adds a camera at the end of <see cref="AppConfig.SavedCameras"/>, with a new name made from the location.</summary>
    /// <param name="values">X, Y, Z, pitch and yaw. The angles are in radians, and the pitch is positive upwards.</param>
    public static void AddCamera(IReadOnlyList<float> values)
    {
        var location = string.Create(CultureInfo.InvariantCulture, $"Camera at {values[0]:F0} {values[1]:F0} {values[2]:F0}");
        var name = location;

        for (var number = 1; Config.SavedCameras.ContainsKey(name); number++)
        {
            name = string.Create(CultureInfo.InvariantCulture, $"{location} (#{number})");
        }

        // Replaces a camera that another app has saved with the same name
        Change(config => config with { SavedCameras = new Dictionary<string, IReadOnlyList<float>>(config.SavedCameras) { [name] = values } });
    }

    /// <summary>Removes a camera from <see cref="AppConfig.SavedCameras"/>.</summary>
    public static void RemoveCamera(string name) => Change(config => config with
    {
        SavedCameras = config.SavedCameras.Where(camera => camera.Key != name).ToDictionary(),
    });

    /// <summary>Gets the place that the main window had when the app was closed, or null without one.</summary>
    public static WindowPlacement? GetWindowPlacement()
    {
        if (Config.WindowWidth <= 0 || Config.WindowHeight <= 0)
        {
            return null;
        }

        var bounds = new Rectangle(Config.WindowLeft, Config.WindowTop, Config.WindowWidth, Config.WindowHeight);
        return new WindowPlacement(bounds, Config.WindowState == MaximizedWindowState);
    }

    public static void SetWindowPlacement(WindowPlacement placement) => Change(config => config with
    {
        WindowTop = placement.Bounds.Top,
        WindowLeft = placement.Bounds.Left,
        WindowWidth = placement.Bounds.Width,
        WindowHeight = placement.Bounds.Height,
        WindowState = placement.IsMaximized ? MaximizedWindowState : 0,
    });

    /// <summary>Saves the changes since the last successful save. After an error, the next save tries them again. UI thread only, one call at a time.</summary>
    public static async Task SaveAsync(Job job)
    {
        if (!CanSave || UnsavedChanges.Count == 0)
        {
            return;
        }

        var config = Config;
        Func<AppConfig, AppConfig>[] changes = [.. UnsavedChanges];

        await job.Run(() => Save(SettingsFilePath, config, changes));

        // Changes made meanwhile wait for the next save, and can have replaced a saved one
        foreach (var change in changes)
        {
            // Only the first occurrence, because the same change can have been made again
            UnsavedChanges.Remove(change);
        }
    }

    /// <summary>Runs changes on the settings file, and keeps all other settings that running apps have saved there. Keys that <see cref="AppConfig"/> doesn't have are lost.</summary>
    /// <param name="path">Path of the settings file.</param>
    /// <param name="config">Settings with the changes, to write when the file is gone or damaged.</param>
    /// <param name="changes">Changes to run, oldest first.</param>
    internal static void Save(string path, AppConfig config, IReadOnlyList<Func<AppConfig, AppConfig>> changes) => RunLocked(() =>
    {
        var text = ReadText(path);
        var saved = text == null ? null : Parse(path, text);

        if (saved != null)
        {
            config = saved with { _VERSION_DO_NOT_MODIFY = SettingsFileCurrentVersion };

            foreach (var change in changes)
            {
                config = change(config);
            }
        }
        else if (text != null)
        {
            RenameDamagedFile(path);
        }

        WriteFile(path, config);
    });

    /// <summary>Runs work while no other running app uses the settings file.</summary>
    private static void RunLocked(Action work)
    {
        // On Linux, each terminal has a session of its own. On Windows, two users would share a name of all sessions.
        var options = new NamedWaitHandleOptions { CurrentSessionOnly = !OperatingSystem.IsLinux() };
        using var mutex = new Mutex(initiallyOwned: false, "Source 2 Viewer settings", options);

        try
        {
            mutex.WaitOne();
        }
        catch (AbandonedMutexException)
        {
            // An app has ended during a save, which leaves the old file or the new one
        }

        try
        {
            work();
        }
        finally
        {
            mutex.ReleaseMutex();
        }
    }

    /// <summary>Reads the settings file, or returns null when there is none.</summary>
    private static string? ReadText(string path)
    {
        if (!File.Exists(path))
        {
            return null;
        }

        using var stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    /// <summary>Parses the text of the settings file, or logs the error and returns null.</summary>
    private static AppConfig? Parse(string path, string text)
    {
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

    /// <summary>Writes a new file, which then replaces the old one in one step.</summary>
    private static void WriteFile(string path, AppConfig config)
    {
        var tempFile = Path.Join(Path.GetDirectoryName(path), Path.GetRandomFileName());

        try
        {
            using (var stream = new FileStream(tempFile, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                SettingsFile.Write(stream, config);

                // The rename below can reach the disk before the content, which a power loss would leave empty
                stream.Flush(flushToDisk: true);
            }

            File.Move(tempFile, path, overwrite: true);
        }
        catch
        {
            File.Delete(tempFile);
            throw;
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
