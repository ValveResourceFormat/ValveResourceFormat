using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.UI.Controls;

/// <summary>List of background tasks above the <see cref="BottomPanelControl"/>, on a blue background.</summary>
public static class TaskStripControl
{
    /// <summary>Height at which the strip begins to scroll, in pixels at 100% scale. Enough for three tasks that run.</summary>
    private const int LargestHeight = 180;

    /// <summary>Width in em that the title and the path each need to share a line.</summary>
    private const int ColumnWidth = 28;

    /// <summary>Space above and below a task, in pixels at 100% scale.</summary>
    private const int EntryPadding = 6;

    private sealed class Strip : ScrollArea
    {
        public override void Draw(Painter painter)
        {
            painter.Box(Place, Theme.Current.TaskBackground);
            base.Draw(painter);
        }
    }

    private sealed class Entry : Control
    {
        /// <summary>Number of errors at the last build, or null before the first one.</summary>
        public int? ErrorCount { get; set; }

        /// <summary>Whether the whole entry is in view at the end of a motion of the strip.</summary>
        public bool IsInView
        {
            get
            {
                var strip = Ui.FindArea(this)!;
                var place = Place;
                place.Offset(0, strip.RemainingMove);
                return strip.ContentPlace.Contains(place);
            }
        }

        public override void Draw(Painter painter) => painter.Box(Place with { Height = painter.LineWidth }, Theme.Current.TaskLine);
    }

    /// <summary>Arranges tasks from top to bottom over the whole width. Scrolls when they are too high.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="name">Name for automation.</param>
    public static Scope TaskStrip(this Ui ui, string name, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var strip = ui.Add<Strip>(Role.ScrollArea, name, file, line, new LayoutStyle
        {
            Width = Sizing.Grow,
            Height = new Sizing(Grows: false, Largest: LargestHeight),
            ScrollsY = true,
        });

        strip.Update(ui);
        return ui.Enter(strip, file, line);
    }

    /// <summary>
    /// Arranges the parts of a task from top to bottom, below a thin line.
    /// The strip scrolls to a new task, and to new errors of a task that was in view.
    /// </summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="name">Name of the task, which is the group of the controls for automation.</param>
    /// <param name="errorCount">Number of errors that make the entry higher.</param>
    public static Scope TaskEntry(this Ui ui, string name, int errorCount, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var entry = ui.Add<Entry>(Role.Group, name, file, line, new LayoutStyle
        {
            Width = Sizing.Grow,
            Padding = new Edges(Theme.Spacing, EntryPadding, Theme.Spacing, EntryPadding),
            Gap = Theme.SmallSpacing,
        });

        if (errorCount != entry.ErrorCount)
        {
            // Another task in view can have a table that the user reads
            if (entry.ErrorCount == null || entry.IsInView)
            {
                ui.ScrollIntoView(entry, isSmooth: true);
            }

            entry.ErrorCount = errorCount;
        }

        var scope = ui.Enter(entry, file, line);
        ui.GroupName = name;
        return scope;
    }

    /// <summary>Shows the title and the path beside each other, or below each other in a narrow window. The bar and the current step follow.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="title">Title with the progress as a text.</param>
    /// <param name="path">Path that the task writes to or reads, or null for none.</param>
    /// <param name="part">Part of the work that is done, see <see cref="ProgressBarControl.ProgressBar"/>.</param>
    /// <param name="step">Current step, or empty for none.</param>
    public static void TaskStatus(this Ui ui, string title, string? path, float? part, string step, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        using (ui.OpenContainer(new LayoutStyle { Width = Sizing.Grow, Gap = Theme.SmallSpacing }, file, line))
        {
            var titleRow = new LayoutStyle
            {
                Arrangement = Arrangement.WrappingRow,
                Width = Sizing.Grow,
                Gap = Theme.SmallSpacing,
                AlignY = Alignment.Center,
            };

            using (ui.OpenContainer(titleRow, file, line))
            {
                AddPart(ui, "Task", title, TextSize.Normal, file, line);

                if (path != null)
                {
                    AddPart(ui, "Path", path, TextSize.Small, file, line);
                }
            }

            ui.ProgressBar("Progress", part, file: file, line: line);

            if (step.Length > 0)
            {
                AddPart(ui, "Step", step, TextSize.Small, file, line);
            }
        }
    }

    /// <summary>Adds a text on one line that grows from <see cref="ColumnWidth"/>, so that a changing text moves nothing. A small text is soft.</summary>
    private static void AddPart(Ui ui, string name, string text, TextSize size, string file, int line)
    {
        using (ui.Item(name, file, line))
        using (TextPart.Open(ui, name, text, new LayoutStyle { Width = Sizing.Grow }, file, line))
        {
            var item = ItemText.Add(ui, text, size, new LayoutStyle { Width = Sizing.Grow });
            item.FixedWidth = ColumnWidth;
            item.IsSoft = size == TextSize.Small;

            // Cutting the end of a title keeps the percent
            item.Cut = item.IsSoft ? TextCut.Middle : TextCut.End;
        }
    }
}
