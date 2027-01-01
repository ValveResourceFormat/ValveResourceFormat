using System.Linq;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.UI.Controls;

namespace ValveResourceFormat.App.Main;

/// <summary>Key hints for the keys of the app, which work in most views.</summary>
internal static class AppKeyHints
{
    private static readonly KeyHint CloseTab = new("Ctrl+W", "Close tab", AppIcons.Icons["Keys.Ctrl"], AppIcons.Icons["Keys.W"]);

    public static KeyHint[] All { get; } =
    [
        new("Ctrl+F", "Find", AppIcons.Icons["Keys.Ctrl"], AppIcons.Icons["Keys.F"]),
        new("Ctrl+O", "Open", AppIcons.Icons["Keys.Ctrl"], AppIcons.Icons["Keys.O"]),
        CloseTab,
        new("Ctrl+Q", "Close all tabs", AppIcons.Icons["Keys.Ctrl"], AppIcons.Icons["Keys.Q"]),
        new("Ctrl+E", "Close tabs right", AppIcons.Icons["Keys.Ctrl"], AppIcons.Icons["Keys.E"]),
    ];

    /// <summary>Key hints for a tab that can't be closed.</summary>
    public static KeyHint[] WithoutClose { get; } = [.. All.Where(static hint => hint != CloseTab)];
}
