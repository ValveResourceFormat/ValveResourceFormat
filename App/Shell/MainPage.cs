using Source2Viewer.Files;
using Source2Viewer.Main;
using Source2Viewer.UI.Controls;
using Source2Viewer.UI.Core;

namespace Source2Viewer.Shell;

/// <summary>Content of the main window: the title bar, and below it the tabs.</summary>
internal sealed class MainPage(App app, AppWindow window)
{
    /// <summary>Title of the window without tabs.</summary>
    private readonly string EmptyTitle = AppWindow.FormatTitle(null);

    public void Build(Ui ui)
    {
        BuildTitleBar(ui);
        HandleTabShortcuts(ui);
        BuildPane(ui, app.Pane);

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

            ui.Space();

            if (ui.TitleBarButton(AppIcons.Icons["Discord"], "Discord"))
            {
                Links.OpenUrl(app, Links.DiscordUrl);
            }

            ui.WindowButtons(window.IsMaximized);
        }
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

    private void BuildPane(Ui ui, Pane pane)
    {
        using (ui.Item(pane))
        {
            if (pane.Tabs != null)
            {
                BuildTabs(ui, pane.Tabs);
                return;
            }

            using (ui.Row())
            {
                BuildPane(ui, pane.Left!);
                BuildPane(ui, pane.Right!);
            }
        }
    }

    private void BuildTabs(Ui ui, TabList tabs)
    {
        using (ui.Column())
        {
            var result = ui.TabBar("Tabs", tabs.Tabs, tabs.Selected);

            if (result.Selected != null)
            {
                tabs.Select(result.Selected, movesFocus: !result.IsByKey);
            }

            if (result.Closed != null)
            {
                tabs.Close(result.Closed);
            }

            if (tabs.Selected != null)
            {
                // Before the content is built, which can open a tab
                if (ui.IsUsed(tabs.Selected.Page))
                {
                    app.ActiveTabs = tabs;
                }

                ui.BuildPage(tabs.Selected.Page);
            }
        }
    }
}
