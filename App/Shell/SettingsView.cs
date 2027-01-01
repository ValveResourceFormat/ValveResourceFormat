using System.Globalization;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using ValveResourceFormat.App.Configuration;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.App.Platform;
using ValveResourceFormat.IO;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.App.Shell;

/// <summary>Page with the settings of the user, the updates and texts about the app. Each change counts at once, and <see cref="MainPage"/> saves when the page no longer shows.</summary>
internal sealed class SettingsView : View
{
    private static readonly FileType[] SearchPathTypes =
    [
        new("Valve Pak (*.vpk) or gameinfo.gi", "vpk;gi"),
        FileType.All,
    ];

    private static readonly int[] AntiAliasingSampleOptions = [0, 2, 4, 8, 16];
    private static readonly string[] AntiAliasingNames = Array.ConvertAll(AntiAliasingSampleOptions, static samples => string.Create(CultureInfo.InvariantCulture, $"{samples}x"));

    private static readonly int[] ShadowQualityResolutions = [512, 1024, 2048, 4096];
    private static readonly string[] ShadowQualityNames = ["Low", "Medium", "High", "Very High"];

    /// <summary>Names in the order of <see cref="AppTheme"/>.</summary>
    private static readonly string[] ThemeNames = Enum.GetNames<AppTheme>();

    /// <summary>Names and icons of the sections in the order of <see cref="SettingsSection"/>.</summary>
    private readonly PageSections Sections = new(
        ["General", "Quick file preview", "3D views", "Camera", "Search paths", "Updates", "About"],
        [
            AppIcons.Icons["SettingsGeneral"],
            AppIcons.Icons["SettingsPreview"],
            AppIcons.Icons["SettingsViews"],
            AppIcons.Icons["SettingsCamera"],
            AppIcons.Icons["SettingsSearchPaths"],
            AppIcons.Icons["SettingsUpdates"],
            AppIcons.Icons["SettingsAbout"],
        ]);

    /// <summary>Section whose first control gets the focus when the tab opens.</summary>
    private readonly SettingsSection FirstSection;

    private readonly UpdateSettings Updates;

    private readonly AboutSettings About;

    /// <summary>Rows with <see cref="AppConfig.GameSearchPaths"/>.</summary>
    private readonly TextRows SearchPaths = new([], "No search paths", GetSearchPathIcon);

    /// <summary>Whether the last frame of the page showed any part of the updates.</summary>
    public bool ShowsUpdates => Sections.IsInSight((int)SettingsSection.Updates);

    private SettingsView(Tab tab, SettingsSection firstSection) : base(tab)
    {
        FirstSection = firstSection;
        Updates = new UpdateSettings(tab);
        About = new AboutSettings(tab);
        Sections.ScrollTo((int)firstSection, isSmooth: false);
    }

    /// <summary>Creates the tab, which opens at a section.</summary>
    public static Tab CreateTab(Application app, SettingsSection firstSection)
        => new(app, "Settings", AppIcons.Icons["Settings"], (tab, _) => Task.FromResult<View>(new SettingsView(tab, firstSection)));

    public void ScrollTo(SettingsSection section) => Sections.ScrollTo((int)section, isSmooth: true);

    /// <inheritdoc cref="UpdateSettings.Check"/>
    public void CheckForUpdates() => Updates.Check();

    public override void Build(Ui ui)
    {
        using (ui.SectionPage("Settings page", Sections))
        {
            using (OpenSection(ui, SettingsSection.General))
            {
                BuildGeneral(ui);
            }

            using (OpenSection(ui, SettingsSection.QuickPreview))
            {
                BuildQuickPreview(ui);
            }

            using (OpenSection(ui, SettingsSection.Views))
            {
                BuildViews(ui);
            }

            using (OpenSection(ui, SettingsSection.Camera))
            {
                BuildCamera(ui);
            }

            using (OpenSection(ui, SettingsSection.SearchPaths, "Game content search paths"))
            {
                BuildSearchPaths(ui);
            }

            using (OpenSection(ui, SettingsSection.Updates))
            {
                Updates.Build(ui);
            }

            using (OpenSection(ui, SettingsSection.About))
            {
                About.Build(ui);
            }

            using (ui.Row())
            {
                ui.Space();
                ui.Label("No regrets, Mr. Freeman", isSoft: true);
                ui.Space();
            }
        }
    }

    private Scope OpenSection(Ui ui, SettingsSection section, string? title = null, [CallerLineNumber] int line = 0)
    {
        var scope = ui.PageSection(Sections, (int)section, title, line: line);

        if (section == FirstSection)
        {
            ui.NextIsMain();
        }

        return scope;
    }

    private void BuildGeneral(Ui ui)
    {
        using (ui.SettingRow("Theme", SettingKind.Buttons))
        {
            BuildTheme(ui);
        }

        using (ui.SettingRow("Text viewer font size"))
        {
            ui.NumberField("", Settings.TextViewerFontSize, 8, 24);
        }

        using (ui.SettingRow("Volume", $"{Settings.Config.Volume:0%}"))
        {
            ui.Slider("", Settings.Volume, 0, 1, keyStep: 0.05);
        }

        BuildSmoothTransitions(ui);
        ui.SettingCheckbox("Open explorer on start", Settings.OpensExplorerOnStart);
    }

    private void BuildTheme(Ui ui)
    {
        var index = (int)Settings.Config.Theme;

        if (ui.Switcher("", ref index, ThemeNames))
        {
            Settings.Theme.Set((AppTheme)index);
            Tab.App.UpdateTheme();
        }
    }

    /// <summary>Shows whether transitions run now, which the system decides until the user changes the box.</summary>
    private void BuildSmoothTransitions(Ui ui)
    {
        var isSmooth = Settings.Config.SmoothTransitions ?? Tab.App.Platform.InputSettings.RunsTransitions;

        if (ui.SettingCheckbox("Smooth transitions", ref isSmooth))
        {
            Settings.SmoothTransitions.Set(isSmooth);
        }
    }

    private static void BuildQuickPreview(Ui ui)
    {
        ui.SettingCheckbox("Preview files after selecting", Settings.PreviewsFiles);
        ui.SettingCheckbox("Auto play sounds", Settings.PlaysPreviewedSounds);
    }

    private static void BuildViews(Ui ui)
    {
        using (ui.SettingRow("Anti-aliasing", SettingKind.Buttons))
        {
            BuildAntiAliasing(ui);
        }

        using (ui.SettingRow("Shadow quality", SettingKind.Buttons))
        {
            BuildShadowQuality(ui);
        }

        using (ui.SettingRow("Max texture size"))
        {
            ui.NumberField("", Settings.MaxTextureSize, 16, 10240, step: 64);
        }

        ui.SettingCheckbox("Vertical Sync", Settings.Vsync);
        ui.SettingCheckbox("Display FPS", Settings.DisplayFps);
    }

    /// <summary>Selects the next lower choice when <see cref="AppConfig.AntiAliasingSamples"/> is between two.</summary>
    private static void BuildAntiAliasing(Ui ui)
    {
        var selectedSamples = -1;

        for (var i = 0; i < AntiAliasingSampleOptions.Length; i++)
        {
            if (Settings.Config.AntiAliasingSamples >= AntiAliasingSampleOptions[i])
            {
                selectedSamples = i;
            }
        }

        if (ui.Switcher("", ref selectedSamples, AntiAliasingNames))
        {
            Settings.AntiAliasingSamples.Set(AntiAliasingSampleOptions[selectedSamples]);
        }
    }

    /// <summary>Selects the next higher choice when <see cref="AppConfig.ShadowResolution"/> is between two.</summary>
    private static void BuildShadowQuality(Ui ui)
    {
        var shadowQualityIndex = ShadowQualityResolutions.Length - 1;

        for (var i = 0; i < ShadowQualityResolutions.Length; i++)
        {
            if (Settings.Config.ShadowResolution <= ShadowQualityResolutions[i])
            {
                shadowQualityIndex = i;
                break;
            }
        }

        if (ui.Switcher("", ref shadowQualityIndex, ShadowQualityNames))
        {
            Settings.ShadowResolution.Set(ShadowQualityResolutions[shadowQualityIndex]);
        }
    }

    private static void BuildCamera(Ui ui)
    {
        using (ui.SettingRow("Camera FOV"))
        {
            ui.NumberField("", Settings.FieldOfView, 1, 170, decimals: 6);
        }

        using (ui.SettingRow("Viewmodel FOV"))
        {
            ui.NumberField("", Settings.ViewmodelFieldOfView, 50, 70, decimals: 6);
        }

        using (ui.SettingRow("Mouse sensitivity", $"{Settings.Config.MouseSensitivity:0.0}"))
        {
            ui.Slider("", Settings.MouseSensitivity, 0, 8, step: 0.1);
        }

        ui.SettingCheckbox("Smooth camera", Settings.SmoothCamera);
    }

    private void BuildSearchPaths(Ui ui)
    {
        SearchPaths.Set(Settings.Config.GameSearchPaths);
        ui.PathList("Search paths", SearchPaths);

        using (ui.SettingBlock())
        using (ui.Row(wraps: true, hasSpacing: true))
        {
            if (ui.Button("Add .vpk or gameinfo.gi"))
            {
                Tab.Jobs.Start("Add a file to the search paths", AddFileAsync);
            }

            if (ui.Button("Add folder"))
            {
                Tab.Jobs.Start("Add a folder to the search paths", AddFolderAsync);
            }

            // Keeps the button at the right end, also in a line of its own
            using (ui.Row())
            {
                ui.Space();

                using (ui.Disable(SearchPaths.SelectedText == null))
                {
                    if (ui.Button("Remove"))
                    {
                        Settings.RemoveSearchPath(SearchPaths.SelectedText!);
                        SearchPaths.SelectedText = null;
                    }
                }
            }
        }
    }

    /// <summary>Gets the icon of a package or a folder. Never asks the disk, which can be slow.</summary>
    private static Icon GetSearchPathIcon(string path)
    {
        var isPackage = path.EndsWith(".vpk", StringComparison.OrdinalIgnoreCase);
        return isPackage ? AppIcons.ForExtension("vpk") : AppIcons.Icons["Folder"];
    }

    private async Task AddFileAsync(Job job)
    {
        if (await AppFileDialogs.OpenFile(Tab.App, job, title: null, SearchPathTypes) is not { } file)
        {
            return;
        }

        // The other files of a split package can't be opened alone
        var path = await job.Run(() => PackageFileNames.TryGetArchiveChunkDirectoryFile(file, out var directoryFile) ? directoryFile : file);

        if (Settings.AddSearchPath(path))
        {
            AppFileDialogs.RememberOpenDirectory(path);
        }
    }

    private async Task AddFolderAsync(Job job)
    {
        if (await AppFileDialogs.PickFolder(Tab.App, job, title: null) is { } folder && Settings.AddSearchPath(folder))
        {
            Settings.Change(config => config with { OpenDirectory = folder });
        }
    }
}
