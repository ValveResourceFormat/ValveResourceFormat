using System.Drawing;
using System.Linq;
using System.Threading.Channels;
using System.Threading.Tasks;
using ValveResourceFormat.App.Configuration;
using ValveResourceFormat.App.Export;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.App.PackageBrowser;
using ValveResourceFormat.App.Platform;
using ValveResourceFormat.App.Welcome;
using ValveResourceFormat.IO;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;
using ValveResourceFormat.Utils;

namespace ValveResourceFormat.App.Shell;

/// <summary>Content of the main window: the title bar with the tab bars, the selected tabs and the bottom panel.</summary>
internal sealed class MainPage(Application app, AppWindow window)
{
    /// <summary>Size of the window without a saved size, at 100% scale, frame included. A smaller work area limits the window.</summary>
    public static readonly Size FirstWindowSize = new(1280, 720);

    /// <summary>Smallest height of the window at 100% scale, frame included. The title bar decides the smallest width.</summary>
    public const int SmallestWindowHeight = 380;

    /// <summary>Height at 100% scale that the list of tasks leaves to a tab. Enough for the search bar and some rows of a package.</summary>
    private const int SmallestPageHeight = 190;

    /// <summary>Rows and filter of the explorer, which stay when the tab closes.</summary>
    private readonly Explorer Explorer = new(app);

    private readonly TaskStrip TaskStrip = new(app);

    private static readonly FileType[] OpenFileTypes =
    [
        new("Valve Resource Format (*.*_c, *.vpk)", GetExtensions()),
        FileType.All,
    ];

    private static readonly Shortcut CloseTab = new(Key.W, Ctrl: true);
    private static readonly Shortcut CloseAllTabs = new(Key.Q, Ctrl: true);
    private static readonly Shortcut CloseTabsToRight = new(Key.E, Ctrl: true);

    /// <summary>Settings in the last build, or null while another tab is selected.</summary>
    private SettingsView? ShownSettings;

    /// <summary>Whether the frame before had <see cref="ShownSettings"/>.</summary>
    private bool HasShownSettings;

    /// <summary>Items of the app in the system menu of the window.</summary>
    public (string Text, Action Choose)[] SystemMenuItems => [
        ("Website", () => Choose(() => Links.OpenUrl(app, Links.WebsiteUrl))),
        ("Settings", () => Choose(() => OpenSettings())),
        ("About", () => Choose(() => OpenSettings(SettingsSection.About))),
    ];

    public void Build(Ui ui)
    {
        ShownSettings = null;

        // Another tab or an error ends fullscreen
        if (window.FullscreenView != app.ActiveTab.ShownView)
        {
            window.FullscreenView = null;
        }

        var isFullscreen = window.IsFullscreen;

        if (!isFullscreen)
        {
            HandleTabShortcuts(ui);
            BuildTitleBar(ui);
        }

        BuildPages(ui, app.Pane);

        if (!isFullscreen)
        {
            TaskStrip.Build(ui);
            BuildBottomPanel(ui);
        }

        window.Title = app.ActiveTab.WindowTitle;
        window.Badge = GetBadge();
    }

    /// <summary>Gets the badge with the game of the selected tab, or the mark of an automated app.</summary>
    private TaskbarBadge? GetBadge()
    {
        if (Automation.IsEnabled)
        {
            return new TaskbarBadge(AppIcons.Icons["McpBadge"], "MCP");
        }

        return app.ActiveTab switch
        {
            // The load of a file on disk finds the game. A file in a package has the game of the package.
            { File.GameInfo: { SteamAppId: not 0 } game } => CreateBadge(game.SteamAppId, game.Name),

            // A text looks for no game while it loads
            { Game: { } installed } => CreateBadge(installed.AppID, installed.AppName),

            _ => null,
        };
    }

    /// <summary>Creates the badge of a game, or returns null while the icon loads and for a game without one.</summary>
    private static TaskbarBadge? CreateBadge(int appID, string? name)
        => AppIcons.ForGame(appID) is { } icon ? new TaskbarBadge(icon, name) : null;

    private void BuildTitleBar(Ui ui)
    {
        using (ui.TitleBar())
        {
            BuildTitleRow(ui);
            BuildTabBars(ui, app.Pane);
        }
    }

    private void BuildTitleRow(Ui ui)
    {
        using (ui.TitleRow())
        {
            if (app.Platform.DrawsTitleBar)
            {
                BuildLogo(ui);
            }

            BuildMenuBar(ui);
            ui.Space();

            if (ui.TitleBarButton(AppIcons.Icons["Discord"], "Discord"))
            {
                Links.OpenUrl(app, Links.DiscordUrl);
            }

            if (app.Platform.DrawsTitleBar)
            {
                ui.WindowButtons(window.IsMaximized);
            }
        }
    }

    /// <summary>Builds the logo, which opens the system menu, and the name of the app.</summary>
    private void BuildLogo(Ui ui)
    {
        if (ui.TitleBarLogo(AppIcons.Icons["Logo"], "System menu") is { } position)
        {
            app.Platform.OpenSystemMenu(window.PlatformWindow, position);
        }

        ui.TitleBarName(AppInfo.Name);
    }

    private void BuildMenuBar(Ui ui)
    {
        using (ui.MenuBar("Menu bar"))
        {
            using (ui.Menu("File", AppIcons.Icons["Folder"], accessKey: 'I'))
            {
                if (ui.MenuItem("Open", AppIcons.Icons["Open"], new(Key.O, Ctrl: true), accessKey: 'O'))
                {
                    app.Jobs.Start("Open files", OpenFilesAsync);
                }

                ui.MenuSeparator();

                if (app.Installation is { } installation)
                {
                    using (ui.Disable(installation.IsInstalling))
                    {
                        if (ui.MenuItem(installation.ButtonText, AppIcons.Icons["VPKLink"]))
                        {
                            installation.Start();
                        }
                    }
                }

                if (ui.MenuItem("Create VPK", AppIcons.Icons["VPKCreate"]))
                {
                    PackageEditor.OpenNew(app);
                }

                if (ui.MenuItem("Create VPK from folder", AppIcons.Icons["VPKCreateFromFolder"]))
                {
                    app.Jobs.Start("Create VPK from folder", job => PackageEditor.CreateFromChosenFolderAsync(app, job));
                }

                if (ui.MenuItem("Edit VPK", AppIcons.Icons["VPKEdit"]))
                {
                    app.Jobs.Start("Edit VPK", job => PackageEditor.OpenChosenAsync(app, job));
                }

                ui.MenuSeparator();

                if (ui.MenuItem("Open welcome screen", AppIcons.Icons["WelcomeScreen"]))
                {
                    OpenWelcomePage();
                }

#if DEBUG
                if (ui.MenuItem("Validate shaders", AppIcons.Icons["ValidateShaders"]))
                {
                    ShaderValidation.Start(app);
                }
#endif
            }

            if (ui.MenuItem("Explorer", AppIcons.Icons["Explorer"]))
            {
                OpenExplorer(app.ActiveTabs);
            }

            if (ui.MenuItem("Settings", AppIcons.Icons["Settings"]))
            {
                OpenSettings();
            }
        }
    }

    /// <summary>Whether a start with these files searches for the installed games, unless the gallery is open.</summary>
    /// <param name="files">Files of the command line.</param>
    public static bool ListsGamesAtStart(IReadOnlyList<string> files)
        => Settings.IsFirstStart || (files.Count == 0 && Settings.OpensExplorerOnStart.Value);

    /// <summary>
    /// Opens the welcome page at the first start, and the files after it. Later starts without files open the explorer when the setting is on.
    /// </summary>
    /// <param name="files">Files of the command line.</param>
    /// <param name="gameScan">Running <see cref="GameScan"/>, or null when the explorer starts one.</param>
    public void OpenFirstTabs(IReadOnlyList<string> files, ChannelReader<ExplorerGame>? gameScan = null)
    {
        // The gallery can be open already, beside the console
        var isEmpty = app.ActiveTab.IsPinned;
        var listsGames = isEmpty && ListsGamesAtStart(files);

        if (listsGames)
        {
            Explorer.StartScan(gameScan);
        }

        // An agent opens the pages when needed, and finds the games there
        if (listsGames && !Automation.IsEnabled)
        {
            if (Settings.IsFirstStart)
            {
                OpenWelcomePage();
            }
            else
            {
                OpenExplorer(app.ActiveTabs);
            }
        }

        app.OpenFiles(files);
    }

    /// <summary>Selects the tab with the welcome page, or opens it as the last tab.</summary>
    private void OpenWelcomePage() => app.OpenPage(WelcomeView.CreateTab(app, Explorer), app.ActiveTabs, app.ActiveTabs.Tabs.Count);

    /// <summary>Selects the tab with the explorer, or opens it as the last tab.</summary>
    /// <param name="tabs">Tabs that get a new one.</param>
    private void OpenExplorer(TabList tabs) => app.OpenPage(ExplorerView.CreateTab(app, Explorer), tabs, tabs.Tabs.Count);

    /// <summary>Selects the tab with the settings, or opens it right behind the console.</summary>
    /// <param name="section">Section to scroll to, or null to leave an open page where it is.</param>
    private void OpenSettings(SettingsSection? section = null)
    {
        var tab = app.OpenPage(SettingsView.CreateTab(app, section ?? SettingsSection.General), app.ActiveTabs, 1);

        // A new tab has no view yet, and opens at the section
        if (section != null && tab.View is SettingsView settings)
        {
            settings.ScrollTo(section.Value);
        }
    }

    /// <summary>Shows the updates in the tab with the settings.</summary>
    public void OpenUpdates() => OpenSettings(SettingsSection.Updates);

    /// <summary>Runs an item of the system menu on the UI thread, unless a dialog is open.</summary>
    private void Choose(Action open) => app.UiQueue.Post(() =>
    {
        if (window.Content.TakesInput)
        {
            open();
        }
    });

    /// <summary>
    /// Saves the settings once they no longer show. A field has returned the last typed number by then.
    /// Checks for updates when that section is first in sight, and clears <see cref="UpdateChecker.HasNewError"/>.
    /// </summary>
    public void OnFrameEnded()
    {
        if (HasShownSettings && ShownSettings == null)
        {
            app.SaveSettings();
        }

        HasShownSettings = ShownSettings != null;

        if (ShownSettings is not { ShowsUpdates: true } settings)
        {
            return;
        }

        settings.CheckForUpdates();

        if (UpdateChecker.HasNewError)
        {
            // In the queue, because the next frame then takes the button away
            app.UiQueue.Post(static () => UpdateChecker.HasNewError = false);
        }
    }

    /// <summary>Opens the files that the user chooses in a dialog, each in a tab.</summary>
    private async Task OpenFilesAsync(Job job)
    {
        app.OpenFiles(await AppFileDialogs.OpenFiles(app, job, title: null, OpenFileTypes));
    }

    /// <summary>Lists the extensions of all files that the app can open. The dialog has no pattern for all compiled resources.</summary>
    private static string GetExtensions()
    {
        var extensions = Enum.GetValues<ResourceType>()
            .Select(static type => type.GetExtension())
            .OfType<string>()
            .Distinct()
            .Select(static extension => extension + GameFileLoader.CompiledFileSuffix);

        return string.Join(';', [.. extensions, "vpk", "vcs"]);
    }

    /// <summary>Handles the keys that select, reload and close main tabs, wherever the focus is.</summary>
    private void HandleTabShortcuts(Ui ui)
    {
        var tabs = app.ActiveTabs;

        var closes = ui.Shortcut(CloseTab);
        closes |= ui.Shortcut(new(Key.F4, Ctrl: true));

        if (closes)
        {
            tabs.RequestClose(tabs.Selected);
        }

        if (ui.Shortcut(CloseAllTabs))
        {
            tabs.CloseAll();
        }

        if (ui.Shortcut(CloseTabsToRight))
        {
            tabs.CloseToRight(tabs.Selected);
        }

        var reloads = ui.Shortcut(new(Key.F5));
        reloads |= ui.Shortcut(new(Key.R, Ctrl: true));

        if (reloads)
        {
            Reload(tabs.Selected);
        }

        var selectsNext = ui.Shortcut(new(Key.Tab, Ctrl: true), repeats: true);
        selectsNext |= ui.Shortcut(new(Key.PageDown, Ctrl: true), repeats: true);

        if (selectsNext)
        {
            tabs.SelectNext(1);
        }

        var selectsPrevious = ui.Shortcut(new(Key.Tab, Ctrl: true, Shift: true), repeats: true);
        selectsPrevious |= ui.Shortcut(new(Key.PageUp, Ctrl: true), repeats: true);

        if (selectsPrevious)
        {
            tabs.SelectNext(-1);
        }

        for (var i = 0; i < 8; i++)
        {
            if (ui.Shortcut(new(Key.D1 + i, Ctrl: true)))
            {
                tabs.SelectAt(i);
            }
        }

        if (ui.Shortcut(new(Key.D9, Ctrl: true)))
        {
            tabs.SelectLast();
        }
    }

    // Separate from HandleTabShortcuts, which would allocate the captured variable in each call
    private void Reload(Tab tab) => app.Jobs.Start($"Reload {tab.Title}", job => app.OpenOnceAsync(tab, job, () => app.ReopenAsync(tab, job)));

    /// <summary>Builds the tab bars of all panes beside each other.</summary>
    private void BuildTabBars(Ui ui, Pane pane)
    {
        if (pane.Tabs == null)
        {
            using (ui.Row())
            {
                BuildTabBars(ui, pane.Left!);
                BuildTabBars(ui, pane.Right!);
            }

            return;
        }

        using (ui.Item(pane))
        {
            var tabs = pane.Tabs;
            var result = ui.TabBar("Tabs", ExplorerView.Title, tabs.Tabs, tabs.Selected, tabs.SelectionCount);

            if (result.IsPlusClicked)
            {
                OpenExplorer(tabs);
            }

            if (result.Selected != null)
            {
                tabs.Select(result.Selected, movesFocus: !result.IsByKey);
            }

            if (result.Moved != null)
            {
                tabs.Move(result.Moved, result.MovedTo);
            }

            if (result.Closed != null)
            {
                tabs.RequestClose(result.Closed);
            }

            if (result.Menu is { } menu)
            {
                BuildTabMenu(ui, tabs, menu);
            }
        }
    }

    /// <summary>Builds the context menu of a tab. The shortcuts belong to the selected tab, and only show here.</summary>
    private static void BuildTabMenu(Ui ui, TabList tabs, TabBarMenu<Tab> menu)
    {
        using (ui.ContextMenu())
        {
            if (!menu.Tab.IsPinned && ui.MenuItem("Close tab", AppIcons.Icons["CloseTab"], CloseTab, accessKey: 'T'))
            {
                tabs.RequestClose(menu.Tab);
            }

            if (!menu.Tab.IsPinned && (menu.HasLeft || menu.HasRight) && ui.MenuItem("Close all other tabs", AppIcons.Icons["CloseOtherTabs"], accessKey: 'O'))
            {
                tabs.CloseOthers(menu.Tab);
            }

            if (ui.MenuItem("Close all tabs", AppIcons.Icons["CloseAllTabs"], CloseAllTabs, accessKey: 'A'))
            {
                tabs.CloseAll();
            }

            if (menu.HasRight && ui.MenuItem("Close all tabs to right", AppIcons.Icons["CloseAllTabsRight"], CloseTabsToRight, accessKey: 'R'))
            {
                tabs.CloseToRight(menu.Tab);
            }

            if (menu.HasLeft && ui.MenuItem("Close all tabs to left", AppIcons.Icons["CloseAllTabsLeft"], accessKey: 'L'))
            {
                tabs.CloseToLeft(menu.Tab);
            }

            if (menu.Tab.View?.IsMuted is { } isMuted)
            {
                BuildMuteItem(ui, isMuted);
            }

            ui.MenuSeparator();

            if (menu.Tab.File is { } file)
            {
                if (ui.MenuItem("Copy URL", AppIcons.Icons["CopyURL"]))
                {
                    ui.Copy(file.DisplayPath);
                }

                if (ExportMenu.BuildItems(ui) is { } decompile)
                {
                    ExportFile.StartTab(menu.Tab, decompile);
                }
            }

            if (menu.Tab.View is ConsoleView console && ui.MenuItem("Clear console", AppIcons.Icons["ClearLog"]))
            {
                console.Clear();
            }
        }
    }

    private static void BuildMuteItem(Ui ui, IValue<bool> isMuted)
    {
        var text = isMuted.Value ? "Unmute tab" : "Mute tab";

        if (ui.MenuItem(text, AppIcons.Icons["AudioVolume"], accessKey: text[0]))
        {
            isMuted.Set(!isMuted.Value);
        }
    }

    /// <summary>Builds the selected tabs of all panes beside each other.</summary>
    private void BuildPages(Ui ui, Pane pane)
    {
        if (pane.Tabs == null)
        {
            using (ui.Row())
            {
                BuildPages(ui, pane.Left!);
                BuildPages(ui, pane.Right!);
            }

            return;
        }

        using (ui.Area(SmallestPageHeight))
        {
            var tab = pane.Tabs.Selected;
            ShownSettings ??= tab.View as SettingsView;
            ui.BuildPage(tab.Page);
        }
    }

    private void BuildBottomPanel(Ui ui)
    {
        var tab = app.ActiveTab;

        using (ui.BottomPanel())
        {
            ui.PanelTitle(tab.PanelTitle);
            ui.KeyHints(tab.KeyHints);
            BuildUpdateButton(ui);

            if (ui.PanelVersion(AppInfo.PanelVersion))
            {
                OpenUpdates();
            }
        }
    }

    /// <summary>Builds the button for an installed update, or for a newer build of the selected channel. After an error, also for a newer dev build that the channel doesn't offer.</summary>
    private void BuildUpdateButton(Ui ui)
    {
        string text;

        if (UpdateChecker.State.IsInstalled)
        {
            text = "Restart to update";
        }
        else if (Settings.Config.Update.CheckAutomatically && UpdateChecker.IsUpdateAvailable)
        {
            text = "Update Available";
        }
        else if (UpdateChecker.HasNewError && UpdateChecker.Status == UpdateStatus.NewerDev)
        {
            text = "Newer dev build available";
        }
        else
        {
            return;
        }

        if (ui.PanelUpdate(text, AppIcons.Icons["UpdateAvailable"], AppIcons.Icons["UpdateAvailableBlack"]))
        {
            OpenUpdates();
        }
    }
}
