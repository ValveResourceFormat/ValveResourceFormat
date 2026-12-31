using System.Globalization;
using System.IO;
using System.Linq;
using ValveKeyValue;
using ValveResourceFormat.Utils;

namespace ValveResourceFormat.App.Configuration;

/// <summary>Format of the settings file. Mapped by hand, because the type mapping of ValveKeyValue fails with NativeAOT.</summary>
internal static class SettingsFile
{
    /// <summary>Key of <see cref="AppConfig.FieldOfView"/>. Older builds use the name of the property.</summary>
    private const string FieldOfViewKey = "HorizontalFieldOfView";

    /// <summary>
    /// Reads the settings from the text of the file. A missing key keeps the default, and an unknown key is ignored.
    /// Throws when the syntax or the type of any value is wrong.
    /// </summary>
    public static AppConfig Read(string text)
    {
        var root = ParseTexts(text);
        var defaults = new AppConfig();

        var config = new AppConfig
        {
            GameSearchPaths = ReadList(root, nameof(AppConfig.GameSearchPaths)) ?? defaults.GameSearchPaths,
            OpenDirectory = ReadText(root, nameof(AppConfig.OpenDirectory)) ?? defaults.OpenDirectory,
            SaveDirectory = ReadText(root, nameof(AppConfig.SaveDirectory)) ?? defaults.SaveDirectory,
            BookmarkedFiles = ReadList(root, nameof(AppConfig.BookmarkedFiles)) ?? defaults.BookmarkedFiles,
            RecentFiles = ReadList(root, nameof(AppConfig.RecentFiles)) ?? defaults.RecentFiles,
            SavedCameras = ReadCameras(root, nameof(AppConfig.SavedCameras)) ?? defaults.SavedCameras,
            Theme = (AppTheme?)ReadInteger(root, nameof(AppConfig.Theme)) ?? defaults.Theme,
            MaxTextureSize = ReadInteger(root, nameof(AppConfig.MaxTextureSize)) ?? defaults.MaxTextureSize,
            ShadowResolution = ReadInteger(root, nameof(AppConfig.ShadowResolution)) ?? defaults.ShadowResolution,
            FieldOfView = ReadFloat(root, FieldOfViewKey) ?? defaults.FieldOfView,
            ViewmodelFieldOfView = ReadFloat(root, nameof(AppConfig.ViewmodelFieldOfView)) ?? defaults.ViewmodelFieldOfView,
            MouseSensitivity = ReadFloat(root, nameof(AppConfig.MouseSensitivity)) ?? defaults.MouseSensitivity,
            SmoothCameraEnabled = ReadBoolean(root, nameof(AppConfig.SmoothCameraEnabled)) ?? defaults.SmoothCameraEnabled,
            SmoothTransitions = ReadBoolean(root, nameof(AppConfig.SmoothTransitions)),
            AntiAliasingSamples = ReadInteger(root, nameof(AppConfig.AntiAliasingSamples)) ?? defaults.AntiAliasingSamples,
            WindowTop = ReadInteger(root, nameof(AppConfig.WindowTop)) ?? defaults.WindowTop,
            WindowLeft = ReadInteger(root, nameof(AppConfig.WindowLeft)) ?? defaults.WindowLeft,
            WindowWidth = ReadInteger(root, nameof(AppConfig.WindowWidth)) ?? defaults.WindowWidth,
            WindowHeight = ReadInteger(root, nameof(AppConfig.WindowHeight)) ?? defaults.WindowHeight,
            WindowState = ReadInteger(root, nameof(AppConfig.WindowState)) ?? defaults.WindowState,
            Volume = ReadFloat(root, nameof(AppConfig.Volume)) ?? defaults.Volume,
            Vsync = ReadInteger(root, nameof(AppConfig.Vsync)) ?? defaults.Vsync,
            DisplayFps = ReadInteger(root, nameof(AppConfig.DisplayFps)) ?? defaults.DisplayFps,
            QuickFilePreview = ReadInteger(root, nameof(AppConfig.QuickFilePreview)) ?? defaults.QuickFilePreview,
            OpenExplorerOnStart = ReadInteger(root, nameof(AppConfig.OpenExplorerOnStart)) ?? defaults.OpenExplorerOnStart,
            TextViewerFontSize = ReadInteger(root, nameof(AppConfig.TextViewerFontSize)) ?? defaults.TextViewerFontSize,
            PackageGridView = ReadInteger(root, nameof(AppConfig.PackageGridView)) ?? defaults.PackageGridView,
            PackageGridSize = ReadInteger(root, nameof(AppConfig.PackageGridSize)) ?? defaults.PackageGridSize,
            _VERSION_DO_NOT_MODIFY = ReadInteger(root, nameof(AppConfig._VERSION_DO_NOT_MODIFY)) ?? defaults._VERSION_DO_NOT_MODIFY,
            Update = ReadUpdateState(root, nameof(AppConfig.Update)) ?? defaults.Update,
        };

        return MigrateFieldOfView(config, root);
    }

    /// <summary>Writes all settings as text in UTF-8, always in the same order.</summary>
    public static void Write(Stream stream, AppConfig config)
    {
        var root = KVObject.ListCollection();
        root.Add(nameof(AppConfig.GameSearchPaths), CreateList(config.GameSearchPaths));
        root.Add(nameof(AppConfig.OpenDirectory), config.OpenDirectory);
        root.Add(nameof(AppConfig.SaveDirectory), config.SaveDirectory);
        root.Add(nameof(AppConfig.BookmarkedFiles), CreateList(config.BookmarkedFiles));
        root.Add(nameof(AppConfig.RecentFiles), CreateList(config.RecentFiles));
        root.Add(nameof(AppConfig.SavedCameras), CreateCameras(config.SavedCameras));
        root.Add(nameof(AppConfig.Theme), (int)config.Theme);
        root.Add(nameof(AppConfig.MaxTextureSize), config.MaxTextureSize);
        root.Add(nameof(AppConfig.ShadowResolution), config.ShadowResolution);
        root.Add(FieldOfViewKey, config.FieldOfView);
        root.Add(nameof(AppConfig.ViewmodelFieldOfView), config.ViewmodelFieldOfView);
        root.Add(nameof(AppConfig.MouseSensitivity), config.MouseSensitivity);
        root.Add(nameof(AppConfig.SmoothCameraEnabled), config.SmoothCameraEnabled);

        if (config.SmoothTransitions is { } smoothTransitions)
        {
            root.Add(nameof(AppConfig.SmoothTransitions), smoothTransitions);
        }

        root.Add(nameof(AppConfig.AntiAliasingSamples), config.AntiAliasingSamples);
        root.Add(nameof(AppConfig.WindowTop), config.WindowTop);
        root.Add(nameof(AppConfig.WindowLeft), config.WindowLeft);
        root.Add(nameof(AppConfig.WindowWidth), config.WindowWidth);
        root.Add(nameof(AppConfig.WindowHeight), config.WindowHeight);
        root.Add(nameof(AppConfig.WindowState), config.WindowState);
        root.Add(nameof(AppConfig.Volume), config.Volume);
        root.Add(nameof(AppConfig.Vsync), config.Vsync);
        root.Add(nameof(AppConfig.DisplayFps), config.DisplayFps);
        root.Add(nameof(AppConfig.QuickFilePreview), config.QuickFilePreview);
        root.Add(nameof(AppConfig.OpenExplorerOnStart), config.OpenExplorerOnStart);
        root.Add(nameof(AppConfig.TextViewerFontSize), config.TextViewerFontSize);
        root.Add(nameof(AppConfig.PackageGridView), config.PackageGridView);
        root.Add(nameof(AppConfig.PackageGridSize), config.PackageGridSize);
        root.Add(nameof(AppConfig._VERSION_DO_NOT_MODIFY), config._VERSION_DO_NOT_MODIFY);
        root.Add(nameof(AppConfig.Update), CreateUpdateState(config.Update));

        KVSerializer.Create(KVSerializationFormat.KeyValues1Text).Serialize(stream, root, nameof(ValveResourceFormat));
    }

    private static KVObject CreateUpdateState(AppUpdateState update)
    {
        var result = KVObject.ListCollection();
        result.Add(nameof(AppUpdateState.CheckAutomatically), update.CheckAutomatically);
        result.Add(nameof(AppUpdateState.Channel), (int)update.Channel);
        result.Add(nameof(AppUpdateState.NextCheck), update.NextCheck);
        result.Add(nameof(AppUpdateState.Version), update.Version);
        result.Add(nameof(AppUpdateState.LatestDevBuild), update.LatestDevBuild);
        result.Add(nameof(AppUpdateState.LatestStableVersion), update.LatestStableVersion);
        return result;
    }

    private static KVObject CreateCameras(IReadOnlyDictionary<string, IReadOnlyList<float>> cameras)
    {
        var result = KVObject.ListCollection();

        foreach (var (name, camera) in cameras)
        {
            result.Add(name, CreateList(camera.Select(static value => (KVObject)value)));
        }

        return result;
    }

    private static KVObject CreateList(IEnumerable<string> texts) => CreateList(texts.Select(static text => (KVObject)text));

    /// <summary>Creates an object with the keys "0", "1" and so on.</summary>
    private static KVObject CreateList(IEnumerable<KVObject> elements)
    {
        var list = KVObject.ListCollection();

        foreach (var element in elements)
        {
            list.Add(list.Count.ToString(CultureInfo.InvariantCulture), element);
        }

        return list;
    }

    /// <summary>Applies the field of view under the key that older builds read and write.</summary>
    private static AppConfig MigrateFieldOfView(AppConfig config, KVObject root)
    {
        // Builds that only know the legacy key drop the horizontal key when they save and write their own version
        if (ReadFloat(root, nameof(AppConfig.FieldOfView)) is not { } legacyFieldOfView)
        {
            return config;
        }

        config = config with { FieldOfView = legacyFieldOfView };

        if (config._VERSION_DO_NOT_MODIFY >= 16)
        {
            return config;
        }

        // version 16: field of view changed from vertical to horizontal at 4:3
        var oldVerticalRadians = float.DegreesToRadians(config.FieldOfView);
        var horizontalAt4By3Radians = 2f * MathF.Atan(MathF.Tan(oldVerticalRadians * 0.5f) * (4f / 3f));

        return config with { FieldOfView = float.RadiansToDegrees(horizontalAt4By3Radians) };
    }

    private static AppUpdateState? ReadUpdateState(KVObject root, string key)
    {
        if (Find(root, key, KVValueType.Collection) is not { } update)
        {
            return null;
        }

        var defaults = new AppUpdateState();

        return new AppUpdateState
        {
            CheckAutomatically = ReadBoolean(update, nameof(AppUpdateState.CheckAutomatically)) ?? defaults.CheckAutomatically,
            Channel = ReadChannel(update, nameof(AppUpdateState.Channel)) ?? defaults.Channel,
            NextCheck = ReadText(update, nameof(AppUpdateState.NextCheck)) ?? defaults.NextCheck,
            Version = ReadText(update, nameof(AppUpdateState.Version)) ?? defaults.Version,
            LatestDevBuild = ReadInteger(update, nameof(AppUpdateState.LatestDevBuild)) ?? defaults.LatestDevBuild,
            LatestStableVersion = ReadText(update, nameof(AppUpdateState.LatestStableVersion)) ?? defaults.LatestStableVersion,
        };
    }

    /// <summary>Parses the file with every value as text, because the parser reads "20.0" as the number 20.</summary>
    private static KVObject ParseTexts(string text)
    {
        var (_, tokens) = KVSerializer.Create(KVSerializationFormat.KeyValues1Text).DeserializeWithSourceMap(text);

        var file = KVObject.ListCollection();
        var parents = new Stack<KVObject>([file]);
        var key = string.Empty;

        foreach (var (start, end, type) in tokens)
        {
            var token = text[start..end].Trim('"');

            switch (type)
            {
                case KVTokenType.Key:
                    key = token;
                    break;

                case KVTokenType.String:
                    parents.Peek().Add(key, token);
                    break;

                case KVTokenType.ObjectStart:
                    var child = KVObject.ListCollection();
                    parents.Peek().Add(key, child);
                    parents.Push(child);
                    break;

                case KVTokenType.ObjectEnd:
                    parents.Pop();
                    break;
            }
        }

        // The parser accepts only files with exactly one root, whose name doesn't matter
        return Expect(file[0], KVValueType.Collection);
    }

    /// <summary>Finds the last value with the key, ignoring case. Throws when the value has another type.</summary>
    private static KVObject? Find(KVObject parent, string key, KVValueType type)
    {
        var value = parent.Children.LastOrDefault(child => child.Key.Equals(key, StringComparison.OrdinalIgnoreCase)).Value;
        return value == null ? null : Expect(value, type);
    }

    private static KVObject Expect(KVObject value, KVValueType type)
        => value.ValueType == type ? value : throw new InvalidDataException($"Expected a {type} instead of a {value.ValueType}.");

    private static string? ReadText(KVObject parent, string key)
        => Find(parent, key, KVValueType.String) is { } value ? (string)value : null;

    private static float? ReadFloat(KVObject parent, string key)
        => Find(parent, key, KVValueType.String) is { } value ? (float)ReadNumber(value) : null;

    /// <summary>Reads a whole number, and rounds a decimal one.</summary>
    private static int? ReadInteger(KVObject parent, string key)
        => Find(parent, key, KVValueType.String) is { } value ? Convert.ToInt32(ReadNumber(value)) : null;

    private static UpdateChannel? ReadChannel(KVObject parent, string key)
        => Find(parent, key, KVValueType.String) is { } value ? Enum.Parse<UpdateChannel>((string)value, ignoreCase: true) : null;

    /// <summary>Reads "true", "false" or a number, of which only 0 is false.</summary>
    private static bool? ReadBoolean(KVObject parent, string key)
    {
        if (Find(parent, key, KVValueType.String) is not { } value)
        {
            return null;
        }

        return bool.TryParse((string)value, out var parsed) ? parsed : ReadNumber(value) != 0;
    }

    /// <summary>Reads a number. Throws for any other text, also for a number with thousands separators.</summary>
    private static double ReadNumber(KVObject value)
    {
        var text = (string)value;
        return ValueParsing.TryParseDouble(text, out var number) ? number : throw new InvalidDataException($"Expected a {KVValueType.FloatingPoint} instead of a {text}.");
    }

    private static IReadOnlyList<string>? ReadList(KVObject parent, string key)
        => Find(parent, key, KVValueType.Collection) is { } list ? [.. GetElements(list).Select(static element => (string)element)] : null;

    private static Dictionary<string, IReadOnlyList<float>>? ReadCameras(KVObject parent, string key)
    {
        if (Find(parent, key, KVValueType.Collection) is not { } list)
        {
            return null;
        }

        var cameras = new Dictionary<string, IReadOnlyList<float>>();

        foreach (var (name, camera) in list.Children)
        {
            cameras.TryAdd(name, [.. GetElements(Expect(camera, KVValueType.Collection)).Select(static element => (float)ReadNumber(element))]);
        }

        return cameras;
    }

    /// <summary>Gets the texts of a list with the keys "0", "1" and so on, in any order. Throws when an index is missing.</summary>
    private static IEnumerable<KVObject> GetElements(KVObject list)
    {
        for (var i = 0; i < list.Count; i++)
        {
            yield return Expect(list[i.ToString(CultureInfo.InvariantCulture)], KVValueType.String);
        }
    }
}
