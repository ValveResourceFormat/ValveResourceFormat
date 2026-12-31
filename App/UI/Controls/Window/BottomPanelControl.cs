using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Panel at the bottom of the window, with a title, key hints and the version of the app.</summary>
public static class BottomPanelControl
{
    /// <summary>Width and height of the picture of a key, in pixels at 100% scale. The files have free space around the picture.</summary>
    private const int PictureSize = 28;

    private sealed class Panel : Control
    {
        public override void Draw(Painter painter) => painter.Box(Place, Theme.Current.App);
    }

    /// <summary>Button with the version, with an <see cref="ItemText"/> inside.</summary>
    private sealed class VersionButton : PressableControl
    {
        public string Text { get; set; } = string.Empty;

        public override string Value => Text;

        public override void Draw(Painter painter)
        {
            var theme = Theme.Current;

            if (Look.IsHoveredOrPressed)
            {
                painter.Box(Place, theme.HoverAccent, Theme.FrameRadius);
                painter.Border(Place, theme.Accent, radius: Theme.FrameRadius);
            }

            if (Look.HasFocusRing)
            {
                painter.Border(Place, theme.FocusedFrameLine, radius: Theme.FrameRadius);
            }
        }
    }

    /// <summary>Arranges title, key hints and version from left to right, over the whole width.</summary>
    public static Scope BottomPanel(this Ui ui, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var style = new LayoutStyle
        {
            Arrangement = Arrangement.Row,
            Width = Sizing.Grow,
            Padding = new Edges(Theme.Spacing, Theme.ThinSpacing, Theme.Spacing, Theme.ThinSpacing),
            Gap = Theme.Spacing,
            AlignX = Alignment.End,
            AlignY = Alignment.Center,
        };

        var panel = ui.Add<Panel>(Role.Group, string.Empty, file, line, style);
        return ui.Enter(panel, file, line);
    }

    /// <summary>Shows a title in the space that the key hints leave free. A narrow panel cuts the title, a path in the middle, and then leaves it out, before any key hint.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="title">Title on one line, or an empty text for none.</param>
    public static void PanelTitle(this Ui ui, string title, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        if (title.Length == 0)
        {
            return;
        }

        using (TextPart.Open(ui, "Title", title, new LayoutStyle { Width = Sizing.Grow, HideOrder = 1 }, file, line))
        {
            ItemText.Add(ui, title, TextSize.Small).CutsMiddle = ItemText.IsPath(title);
        }
    }

    /// <summary>Shows key hints, which take no input. A narrow panel leaves out whole hints, the last one first.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="hints">Hints from left to right. The same objects in each build.</param>
    public static void KeyHints(this Ui ui, KeyHint[] hints, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        for (var i = 0; i < hints.Length; i++)
        {
            var hint = hints[i];
            var style = new LayoutStyle
            {
                Arrangement = Arrangement.Row,
                Gap = Theme.ThinSpacing,
                AlignY = Alignment.Center,

                // The title has HideOrder 1
                HideOrder = hints.Length - i + 1,
            };

            using (ui.Item(hint))
            using (TextPart.Open(ui, hint.Keys, hint.Description, style, file, line))
            {
                AddPictures(ui, hint.Pictures);

                var description = ItemText.Add(ui, hint.Description, TextSize.Small);
                description.IsSoft = true;
                description.IsNeverCut = true;
            }
        }
    }

    private static void AddPictures(Ui ui, Icon[] pictures)
    {
        using (ui.Row())
        {
            foreach (var picture in pictures)
            {
                using (ui.Item(picture))
                {
                    ItemIcon.Add(ui, picture, PictureSize);
                }
            }
        }
    }

    /// <summary>Shows a button with the version of the app at the right end of the panel. Never cut or left out.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="version">Text of the version.</param>
    /// <returns>Whether the user pressed the button.</returns>
    public static bool PanelVersion(this Ui ui, string version, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var button = ui.Add<VersionButton>(Role.Button, "Version", file, line, new LayoutStyle { Padding = new Edges(Theme.SmallSpacing) });
        button.Text = version;

        using (ui.Enter(button, file, line))
        {
            ItemText.Add(ui, version, TextSize.Small).IsNeverCut = true;
        }

        return button.IsClicked;
    }
}
