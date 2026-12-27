using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.App.Platform;
using ValveResourceFormat.IO;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.Utils;

namespace ValveResourceFormat.App.Shell;

/// <summary>Content of the main window: the title bar with the tab bars, and the selected tabs below.</summary>
internal sealed class MainPage(Application app, AppWindow window)
{
    /// <summary>Smallest size of the window at 100% scale, frame included. Shows all icons of the title bar.</summary>
    public static readonly Size SmallestWindowSize = new(398, 380);

    /// <summary>Title of the window without tabs.</summary>
    private readonly string EmptyTitle = AppWindow.FormatTitle(null);

    private static readonly FileType[] OpenFileTypes =
    [
        new("Valve Resource Format (*.*_c, *.vpk)", GetExtensions()),
        new("All files (*.*)", "*"),
    ];

    public void Build(Ui ui)
    {
        HandleTabShortcuts(ui);
        BuildTitleBar(ui);
        BuildPages(ui, app.Pane);

        window.Title = app.ActiveTab?.WindowTitle ?? EmptyTitle;
    }

    private void BuildTitleBar(Ui ui)
    {
        using (ui.TitleBar())
        {
            if (ui.TitleBarLogo(AppIcons.Icons["Logo"], "System menu"))
            {
                app.Platform.OpenSystemMenu(window.PlatformWindow);
            }

            using (ui.Column())
            {
                BuildTitleRow(ui);
                BuildTabBars(ui, app.Pane);
            }
        }
    }

    private void BuildTitleRow(Ui ui)
    {
        using (ui.TitleRow())
        {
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
            using (ui.Menu("File", AppIcons.Icons["Folder"]))
            {
                if (ui.MenuItem("Open", AppIcons.Icons["Open"], new(Key.O, Ctrl: true)))
                {
                    app.Jobs.Start("Open files", OpenFilesAsync);
                }
            }

            // TODO: Open the explorer, find, settings and about
            ui.MenuItem("Explorer", AppIcons.Icons["Explorer"]);
            ui.MenuItem("Find", AppIcons.Icons["Find"]);
            ui.MenuItem("Settings", AppIcons.Icons["Settings"]);
            ui.MenuItem("About", AppIcons.Icons["About"]);
        }
    }

    /// <summary>Opens the files that the user chooses in a dialog, each in a tab.</summary>
    private async Task OpenFilesAsync(Job job)
    {
        var files = await AppFileDialogs.OpenFiles(app, job, OpenFileTypes);
        await app.OpenFilesAsync(files, job);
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

    /// <summary>Handles the keys that select and close main tabs, wherever the focus is.</summary>
    private void HandleTabShortcuts(Ui ui)
    {
        var tabs = app.ActiveTabs;

        var closes = ui.Shortcut(new(Key.W, Ctrl: true));
        closes |= ui.Shortcut(new(Key.F4, Ctrl: true));

        if (closes && tabs.Selected != null)
        {
            tabs.Close(tabs.Selected);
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

    /// <summary>Builds the tab bars of all panes beside each other.</summary>
    private static void BuildTabBars(Ui ui, Pane pane)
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
            var result = ui.TabBar("Tabs", tabs.Tabs, tabs.Selected);

            if (result.Selected != null)
            {
                tabs.Select(result.Selected, movesFocus: !result.IsByKey);
            }

            if (result.Closed != null)
            {
                tabs.Close(result.Closed);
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

            // Before the content is built, which can open a tab
            if (ui.IsUsed(tab.Page))
            {
                app.ActiveTabs = pane.Tabs;
            }

            ui.BuildPage(tab.Page);
        }
    }
}
