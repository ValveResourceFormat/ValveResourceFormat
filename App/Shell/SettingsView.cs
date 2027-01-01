using System.Globalization;
using System.Threading.Tasks;
using ValveResourceFormat.App.Configuration;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.App.Platform;
using ValveResourceFormat.IO;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.Shell;

/// <summary>Page with the settings of the user. Each change counts at once, and <see cref="MainPage"/> saves when the page no longer shows.</summary>
internal sealed class SettingsView(Tab tab) : View(tab)
{
    /// <summary>Largest width of the names and controls, in pixels at 100% scale.</summary>
    private const int FormWidth = 360;

    /// <summary>Largest width of a slider, in pixels at 100% scale. A wider value behind the slider must not resize the bar.</summary>
    private const int SliderWidth = 140;

    /// <summary>Largest width of the search paths and the buttons below, in pixels at 100% scale.</summary>
    private const int SearchPathWidth = 500;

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

    /// <summary>Rows with <see cref="AppConfig.GameSearchPaths"/>.</summary>
    private readonly TextRows SearchPaths = new([]);

    public static Tab CreateTab(Application app)
        => new(app, "Settings", AppIcons.Icons["Settings"], static (tab, _) => Task.FromResult<View>(new SettingsView(tab)));

    public override void Build(Ui ui)
    {
        using (ui.Scroll("Settings page"))
        using (ui.Column(hasLargeSpacing: true))
        {
            BuildSearchPaths(ui);
            BuildVideo(ui);
            BuildPreview(ui);
            BuildAudio(ui);
            BuildExplorer(ui);

            using (ui.Row())
            {
                ui.Space();
                ui.Label("No regrets, Mr. Freeman");
                ui.Space();
            }
        }
    }

    private void BuildSearchPaths(Ui ui)
    {
        using (ui.Group("Game content search paths"))
        {
            SearchPaths.Set(Settings.Config.GameSearchPaths);

            // Skip the title of the group, which only folds
            ui.NextIsMain();
            ui.NextMaxWidth(SearchPathWidth);
            ui.PathList("Search paths", SearchPaths);

            ui.NextMaxWidth(SearchPathWidth);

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

                    if (ui.Button("Remove") && SearchPaths.SelectedText is { } path)
                    {
                        Settings.RemoveSearchPath(path);
                        SearchPaths.SelectedText = null;
                    }
                }
            }
        }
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

    private void BuildVideo(Ui ui)
    {
        using (ui.Group("Video settings"))
        {
            ui.NextMaxWidth(FormWidth);

            using (ui.Form())
            {
                using (ui.Row("Anti-aliasing:"))
                {
                    BuildAntiAliasing(ui);
                }

                using (ui.Row("Camera FOV:"))
                {
                    ui.NumberField("", Settings.FieldOfView, 1, 170, decimals: 6);
                }

                using (ui.Row("Viewmodel FOV:"))
                {
                    ui.NumberField("", Settings.ViewmodelFieldOfView, 50, 70, decimals: 6);
                }

                using (ui.Row("Max texture size:"))
                {
                    ui.NumberField("", Settings.MaxTextureSize, 16, 10240, step: 64);
                }

                using (ui.Row("Mouse sensitivity:"))
                {
                    ui.NextMaxWidth(SliderWidth);
                    ui.Slider("", Settings.MouseSensitivity, 0, 8, step: 0.1);
                    ui.Label($"{Settings.Config.MouseSensitivity:0.0}");
                }

                using (ui.Row("Shadow quality:"))
                {
                    BuildShadowQuality(ui);
                }
            }

            ui.Checkbox("Vertical Sync", Settings.Vsync);
            ui.Checkbox("Display FPS", Settings.DisplayFps);
            ui.Checkbox("Smooth camera", Settings.SmoothCamera);
            BuildSmoothTransitions(ui);
        }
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

        if (ui.Dropdown("", ref selectedSamples, AntiAliasingNames))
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

        if (ui.Dropdown("", ref shadowQualityIndex, ShadowQualityNames))
        {
            Settings.ShadowResolution.Set(ShadowQualityResolutions[shadowQualityIndex]);
        }
    }

    /// <summary>Shows whether transitions run now, which the system decides until the user changes the box.</summary>
    private void BuildSmoothTransitions(Ui ui)
    {
        var isSmooth = Settings.Config.SmoothTransitions ?? Tab.App.Platform.InputSettings.RunsTransitions;

        if (ui.Checkbox("Smooth transitions", ref isSmooth))
        {
            Settings.SmoothTransitions.Set(isSmooth);
        }
    }

    private static void BuildPreview(Ui ui)
    {
        using (ui.Group("Quick file preview"))
        {
            ui.Checkbox("Preview files after selecting", Settings.PreviewsFiles);
            ui.Checkbox("Auto play sounds", Settings.PlaysPreviewedSounds);
        }
    }

    private static void BuildAudio(Ui ui)
    {
        using (ui.Group("Audio"))
        {
            ui.NextMaxWidth(FormWidth);

            using (ui.Form())
            using (ui.Row("Volume:"))
            {
                ui.NextMaxWidth(SliderWidth);
                ui.Slider("", Settings.Volume, 0, 1, keyStep: 0.05);
                ui.Label($"{Settings.Config.Volume:0%}");
            }
        }
    }

    private void BuildExplorer(Ui ui)
    {
        using (ui.Group("Explorer"))
        {
            ui.NextMaxWidth(FormWidth);

            using (ui.Form())
            {
                using (ui.Row("Theme:"))
                {
                    BuildTheme(ui);
                }

                using (ui.Row("Text viewer font size:"))
                {
                    ui.NumberField("", Settings.TextViewerFontSize, 8, 24);
                }
            }

            ui.Checkbox("Open explorer on start", Settings.OpensExplorerOnStart);

            if (Tab.App.Installation is { } installation)
            {
                using (ui.Disable(installation.IsInstalling))
                {
                    if (ui.Button(installation.ButtonText))
                    {
                        installation.Start();
                    }
                }
            }
        }
    }

    private void BuildTheme(Ui ui)
    {
        var index = (int)Settings.Config.Theme;

        if (ui.Dropdown("", ref index, ThemeNames))
        {
            Settings.Theme.Set((AppTheme)index);
            Tab.App.UpdateTheme();
        }
    }
}
