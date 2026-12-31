using ValveResourceFormat.App.Files;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.App.Welcome;

/// <summary>Row of the <see cref="Explorer"/>.</summary>
/// <param name="text">Text of the row.</param>
/// <param name="icon">Icon of the row.</param>
internal class ExplorerItem(string text, Icon icon)
{
    public string Text { get; set; } = text;

    /// <summary>Icon of the game with <see cref="IconAppID"/>. The assigned icon while the one of the game loads, and for a game without one.</summary>
    public Icon Icon
    {
        get => AppIcons.ForGame(IconAppID) ?? field;
        set;
    } = icon;

    /// <summary>Id on Steam of the game whose icon the row shows, or null for none.</summary>
    public int? IconAppID { get; set; }

    /// <summary>Path on disk or <c>vpk:</c> link of the file that the row opens, or folder of a game. Null for none.</summary>
    public string? FullPath { get; init; }

    /// <summary>Whether <see cref="Text"/> is a path, which loses the middle in a narrow window.</summary>
    public bool IsPath { get; init; }

    /// <summary>Whether a text is anywhere in <see cref="Text"/> or <see cref="FullPath"/>, whatever the case.</summary>
    public bool Contains(string part)
    {
        if (Text.Contains(part, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return FullPath != null && FullPath.Contains(part, StringComparison.OrdinalIgnoreCase);
    }
}
