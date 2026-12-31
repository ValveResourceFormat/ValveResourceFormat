using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Shows that the content of a tab loads.</summary>
public static class LoadingPanelControl
{
    /// <summary>Largest width of the bar in pixels at 100% scale.</summary>
    private const int BarWidth = 240;

    private sealed class Panel : Control
    {
        private BuildDelay Delay;

        public override bool TakesFocus => false;

        public override bool IsInteractive => true;

        public override PointerShape PointerShape => PointerShape.Wait;

        public bool ShowsContent(Ui ui, TimeSpan elapsed) => Delay.HasPassed(ui, elapsed: elapsed);

        // Hides the unfinished content behind the panel
        public override void Draw(Painter painter) => painter.Box(Place, Theme.Current.AppMiddle);
    }

    /// <summary>
    /// Fills the free space with an icon, a name and a moving bar in the middle.
    /// Stays empty for a moment, so that a quick load doesn't flash.
    /// </summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="icon">Icon of the content.</param>
    /// <param name="name">Path or name of the content.</param>
    /// <param name="status">Current step of the load, or empty.</param>
    /// <param name="elapsed">Time that the content has loaded, which can be longer than the panel shows.</param>
    public static void LoadingPanel(this Ui ui, Icon icon, string name, string status, TimeSpan elapsed, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var panel = ui.Add<Panel>(Role.ProgressBar, "Loading", file, line, new LayoutStyle
        {
            Width = Sizing.Grow,
            Height = Sizing.Grow,
            IgnoresContent = true,
            Padding = new Edges(Theme.Spacing),
            Gap = Theme.Spacing,
            AlignX = Alignment.Center,
            AlignY = Alignment.Center,
        });

        if (!panel.ShowsContent(ui, elapsed))
        {
            return;
        }

        using (ui.Enter(panel, file, line))
        {
            ui.Icon(icon, Theme.IconSize * 3);
            ui.Label(name, wraps: true, isCentered: true);

            // Keeps the height of a line while empty, so that nothing moves
            ui.Label(status, isSoft: true);

            // The panel has the name for automation
            ui.NextMaxWidth(BarWidth);
            ui.ProgressBar(string.Empty, part: null);
        }
    }
}
