using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Base;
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

        /// <summary>Whether the panel is above the buttons over a picture.</summary>
        public override bool IsRaised => true;

        // Hides the unfinished content behind the panel
        public override void Draw(Painter painter) => painter.Box(Place, Theme.Current.AppMiddle);
    }

    /// <summary>State of a <see cref="LoadingBar"/>, which lets the input through to the content below.</summary>
    private sealed class Bar : Control
    {
        public static readonly LayoutStyle Style = new() { Width = Sizing.Grow, Height = Sizing.Grow, IgnoresContent = true };

        private BuildDelay Delay;

        public bool ShowsContent(Ui ui, TimeSpan elapsed) => Delay.HasPassed(ui, elapsed: elapsed);
    }

    /// <summary>
    /// Fills the free space with an icon, a name and a moving bar in the middle.
    /// Stays empty for a moment, so that a quick load doesn't flash.
    /// Build the unfinished content before, inside of <see cref="Ui.Block"/>.
    /// </summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="icon">Icon of the content, or null for none.</param>
    /// <param name="name">Path or name of the content.</param>
    /// <param name="status">Current step of the load, or empty.</param>
    /// <param name="elapsed">Time that the content has loaded, which can be longer than the panel shows.</param>
    public static void LoadingPanel(this Ui ui, Icon? icon, string name, string status, TimeSpan elapsed, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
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
            if (icon != null)
            {
                ui.Icon(icon, Theme.IconSize * 3);
            }

            ui.Label(name, wraps: true, alignment: Alignment.Center);

            // Keeps the height of a line while empty, so that nothing moves
            ui.Label(status, isSoft: true);

            // The panel has the name for automation
            ui.NextMaxWidth(BarWidth);
            ui.ProgressBar(string.Empty, part: null);
        }
    }

    /// <summary>Shows a moving bar at the upper edge of a <see cref="Ui.Stack"/>, over the old content while the next one loads.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="job">Job that loads the next content. Nothing shows for null or after the end.</param>
    public static void LoadingBar(this Ui ui, Job? job, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        if (job is not { Ended.IsCompleted: false })
        {
            return;
        }

        // The empty moment begins again with each job
        using (ui.Item(job, file, line))
        {
            ui.LoadingBar(job.Elapsed, file, line);
        }
    }

    /// <summary>Shows the bar for content that loads without a <see cref="Job"/>. Stays empty for the same moment as the panel.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="elapsed">Time that the next content has loaded.</param>
    public static void LoadingBar(this Ui ui, TimeSpan elapsed, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var bar = ui.Add<Bar>(Role.ProgressBar, "Loading", file, line, Bar.Style);

        if (bar.ShowsContent(ui, elapsed))
        {
            using (ui.Enter(bar, file, line))
            {
                ui.ProgressBar(string.Empty, part: null, isOverlay: true);
            }
        }
    }
}
