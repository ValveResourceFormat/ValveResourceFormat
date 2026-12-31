using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using ValveResourceFormat.App.Configuration;
using ValveResourceFormat.App.Export;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Main;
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

    /// <summary>Title of the window without tabs.</summary>
    private readonly string EmptyTitle = AppWindow.FormatTitle(null);

    /// <summary>Title in the bottom panel without tabs.</summary>
    private readonly string EmptyPanelTitle = AppWindow.FormatPanelTitle(null);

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

    /// <summary>Whether the last build contains the tab with the settings.</summary>
    private bool ShowsSettings;

    /// <summary>Value of <see cref="ShowsSettings"/> in the frame before.</summary>
    private bool HasShownSettings;

    /// <summary>Items of the app in the system menu of the window.</summary>
    public (string Text, Action Choose)[] SystemMenuItems => [
        ("Website", () => Choose(() => Links.OpenUrl(app, Links.WebsiteUrl))),
        ("Settings", () => Choose(OpenSettings)),
        ("About", () => Choose(OpenAbout)),
    ];

    public void Build(Ui ui)
    {
        ShowsSettings = false;
        HandleTabShortcuts(ui);
        BuildTitleBar(ui);
        BuildPages(ui, app.Pane);
        TaskStrip.Build(ui);
        BuildBottomPanel(ui);

        window.Title = app.ActiveTab?.WindowTitle ?? EmptyTitle;
        window.Badge = GetBadge();
    }

    /// <summary>Gets the badge with the game of the selected tab, or the mark of an automated app.</summary>
    private TaskbarBadge? GetBadge()
    {
        if (Automation.IsEnabled)
        {
            return new TaskbarBadge(AppIcons.Icons["McpBadge"], "MCP");
        }

        // The load of a file on disk finds the game. A file in a package has the game of the package.
        if (app.ActiveTab is { Context.GameInfo: { SteamAppId: not 0 } game } && AppIcons.ForGame(game.SteamAppId) is { } icon)
        {
            return new TaskbarBadge(icon, game.Name);
        }

        return null;
    }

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
            if (ui.TitleBarLogo(AppIcons.Icons["Logo"], "System menu") is { } position)
            {
                app.Platform.OpenSystemMenu(window.PlatformWindow, position);
            }

            ui.TitleBarName(AppInfo.Name);
            BuildMenuBar(ui);
            ui.Space();

            if (ui.TitleBarButton(AppIcons.Icons["Discord"], "Discord"))
            {
                Links.OpenUrl(app, Links.DiscordUrl);
            }

            ui.WindowButtons(window.IsMaximized);
        }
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

                if (ui.MenuItem("Open welcome screen", AppIcons.Icons["WelcomeScreen"]))
                {
                    OpenWelcomePage();
                }
            }

            if (ui.MenuItem("Explorer", AppIcons.Icons["Explorer"]))
            {
                OpenExplorer(app.ActiveTabs);
            }

            if (ui.MenuItem("Settings", AppIcons.Icons["Settings"]))
            {
                OpenSettings();
            }

            if (ui.MenuItem("About", AppIcons.Icons["About"]))
            {
                OpenAbout();
            }
        }
    }

    /// <summary>
    /// Opens the welcome page at the first start, and the files after it. Later starts without files open the explorer when the setting is on.
    /// </summary>
    /// <param name="files">Files of the command line.</param>
    public void OpenFirstTabs(IReadOnlyList<string> files)
    {
        // The gallery can be open already
        var isEmpty = app.ActiveTab == null;
        var showsWelcome = isEmpty && Settings.IsFirstStart;
        var showsExplorer = isEmpty && !Settings.IsFirstStart && files.Count == 0 && Settings.OpensExplorerOnStart.Value;

        if (showsWelcome || showsExplorer)
        {
            Explorer.StartScan();
        }

        // An agent opens the pages when needed, and finds the games there
        if (!Automation.IsEnabled)
        {
            if (showsWelcome)
            {
                OpenWelcomePage();
            }
            else if (showsExplorer)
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

    /// <summary>Selects the tab with the settings, or opens the first tab with them.</summary>
    private void OpenSettings() => app.OpenPage(SettingsView.CreateTab(app), app.ActiveTabs, 0);

    /// <summary>Selects the tab "About", or opens it as the first tab.</summary>
    private void OpenAbout() => app.OpenPage(AboutView.CreateTab(app), app.ActiveTabs, 0);

    /// <summary>Runs an item of the system menu on the UI thread, unless a dialog is open.</summary>
    private void Choose(Action open) => app.UiQueue.Post(() =>
    {
        if (window.Content.TakesInput)
        {
            open();
        }
    });

    /// <summary>Saves the settings once they no longer show. A field has returned the last typed number by then.</summary>
    public void OnFrameEnded()
    {
        if (HasShownSettings && !ShowsSettings)
        {
            app.SaveSettings();
        }

        HasShownSettings = ShowsSettings;
    }

    /// <summary>Opens the files that the user chooses in a dialog, each in a tab.</summary>
    private async Task OpenFilesAsync(Job job)
    {
        app.OpenFiles(await AppFileDialogs.OpenFiles(app, job, OpenFileTypes));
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

        if (closes && tabs.Selected != null)
        {
            tabs.RequestClose(tabs.Selected);
        }

        if (ui.Shortcut(CloseAllTabs))
        {
            tabs.CloseAll();
        }

        if (ui.Shortcut(CloseTabsToRight) && tabs.Selected != null)
        {
            tabs.CloseToRight(tabs.Selected);
        }

        var reloads = ui.Shortcut(new(Key.F5));
        reloads |= ui.Shortcut(new(Key.R, Ctrl: true));

        if (reloads && tabs.Selected != null)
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
            if (ui.MenuItem("Close tab", AppIcons.Icons["CloseTab"], CloseTab, accessKey: 'T'))
            {
                tabs.RequestClose(menu.Tab);
            }

            if (menu.Total > 1 && ui.MenuItem("Close all other tabs", AppIcons.Icons["CloseOtherTabs"], accessKey: 'O'))
            {
                tabs.CloseOthers(menu.Tab);
            }

            if (ui.MenuItem("Close all tabs", AppIcons.Icons["CloseAllTabs"], CloseAllTabs, accessKey: 'A'))
            {
                tabs.CloseAll();
            }

            if (menu.Position < menu.Total && ui.MenuItem("Close all tabs to right", AppIcons.Icons["CloseAllTabsRight"], CloseTabsToRight, accessKey: 'R'))
            {
                tabs.CloseToRight(menu.Tab);
            }

            if (menu.Position > 1 && ui.MenuItem("Close all tabs to left", AppIcons.Icons["CloseAllTabsLeft"], accessKey: 'L'))
            {
                tabs.CloseToLeft(menu.Tab);
            }

            if (menu.Tab.Context != null && ExportMenu.BuildItems(ui) is { } decompile)
            {
                ExportFile.StartTab(menu.Tab, decompile);
            }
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

        // Also without tabs, or the other pane would get the whole width
        using (ui.Area())
        {
            var tab = pane.Tabs.Selected;

            if (tab == null)
            {
                return;
            }

            ShowsSettings |= tab.View is SettingsView;
            ui.BuildPage(tab.Page);
        }
    }

    private void BuildBottomPanel(Ui ui)
    {
        var tab = app.ActiveTab;

        using (ui.BottomPanel())
        {
            ui.PanelTitle(tab?.PanelTitle ?? EmptyPanelTitle);
            ui.KeyHints(tab?.KeyHints ?? AppKeyHints.All);

            if (ui.PanelVersion(AppInfo.PanelVersion))
            {
                OpenAbout();
            }
        }
    }
}
