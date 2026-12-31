using System.Drawing;
using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;
using ValveResourceFormat.UI.Text;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Controls that belong together, below a title that folds them.</summary>
public static class GroupControl
{
    /// <summary>Row with the title, a line and an arrow at the right end.</summary>
    private sealed class State : PressableControl
    {
        /// <summary>Space at both ends of the line, in pixels at 100% scale.</summary>
        private const int Gap = Theme.Spacing;

        public static readonly LayoutStyle Style = new()
        {
            Width = Sizing.Grow,
            Padding = new Edges(0, Theme.SmallSpacing, Right: Gap + Theme.ArrowSize, Theme.SmallSpacing),
        };

        public ItemText? Title { get; set; }

        public Content Content { get; set; } = null!;

        public override PointerShape PointerShape => PointerShape.Hand;

        public override bool? IsExpanded => Content.IsOpen;

        public override bool Press(Ui ui, bool isByKey)
        {
            Content.IsOpen = !Content.IsOpen;
            return true;
        }

        public override bool OnInput(Ui ui, in InputEvent input)
        {
            if (input.Kind == InputKind.KeyPressed && input.Modifiers == KeyModifiers.None && input.Key is Key.Left or Key.Right)
            {
                Content.IsOpen = input.Key == Key.Right;
                return true;
            }

            return base.OnInput(ui, input);
        }

        public override bool OnAction(Ui ui, ControlAction action, string? value)
        {
            if (action is not (ControlAction.Expand or ControlAction.Collapse))
            {
                return false;
            }

            Content.IsOpen = action == ControlAction.Expand;
            return true;
        }

        public override void Draw(Painter painter)
        {
            var theme = Theme.Current;

            // Beside the title, which begins at the same edge as the controls below
            var frame = Rectangle.Inflate(Place, painter.Scale.ToPixels(Theme.SmallSpacing), 0);

            if (Look.IsHoveredOrPressed)
            {
                painter.Box(frame, theme.HoveredRow, Theme.FrameRadius);
            }

            if (Look.HasFocusRing)
            {
                painter.Border(frame, theme.FocusedFrameLine, radius: Theme.FrameRadius);
            }

            var lineLeft = Title!.Place.Right + painter.Scale.ToPixels(Gap);
            var lineTop = Place.Y + (Place.Height - painter.LineWidth) / 2;

            // A long title leaves no space for the line
            if (lineLeft < ContentPlace.Right)
            {
                painter.Box(Rectangle.FromLTRB(lineLeft, lineTop, ContentPlace.Right, lineTop + painter.LineWidth), theme.Border);
            }

            var arrowSize = painter.Scale.ToPixels(Theme.ArrowSize);
            var arrow = new Rectangle(Place.Right - arrowSize, Place.Y + (Place.Height - arrowSize) / 2, arrowSize, arrowSize);
            var arrowColor = Content.IsOpen ? theme.OpenTreeArrow : theme.ClosedTreeArrow;
            painter.Chevron(arrow, pointsDown: Content.IsOpen, arrowColor);
        }
    }

    /// <summary>Controls below the title. They fold at once, and only the height in the picture changes in a transition.</summary>
    private sealed class Content : Control
    {
        public static readonly LayoutStyle Style = new()
        {
            Arrangement = Arrangement.Column,
            Width = Sizing.Grow,
            Padding = new Edges(0, Theme.Spacing, 0, Theme.LargeSpacing),
            Gap = Theme.Spacing,
            ClipsY = true,
        };

        /// <summary>Strength of 1 for a folded group, and 0 for an open one.</summary>
        private Fade Folding;

        public bool IsOpen { get; set; } = true;

        /// <summary>Folds or opens the group, and goes on with the transition. Call in each build.</summary>
        public void Update(Ui ui)
        {
            IsFolded = !IsOpen;
            Folding.Update(ui, IsFolded);
            PictureHeightPart = null;

            var target = IsFolded ? 1f : 0f;

            if (Folding.Strength != target)
            {
                PictureHeightPart = 1 - Folding.Strength;
                Ui.FindArea(this)?.KeepOffset();
            }
        }
    }

    /// <summary>
    /// Arranges controls from top to bottom below a title, over the free width. A long title is cut with "...".
    /// The user can fold the group, which hides the controls, while the shortcuts inside go on working.
    /// A group without controls doesn't show.
    /// </summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="title">Title, which is also the group of the controls for automation.</param>
    public static Scope Group(this Ui ui, string title, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        ui.OpenContainer(new LayoutStyle { Arrangement = Arrangement.Column, Width = Sizing.Grow, HidesWithoutContent = true }, file, line);
        var row = ui.Add<State>(Role.Group, title, file, line, State.Style);

        using (ui.Enter(row, file, line))
        {
            row.Title = ItemText.Add(ui, title, TextSize.Normal, font: TextFont.Bold);
        }

        var content = ui.Add<Content>(Role.Group, string.Empty, file, line, Content.Style);
        row.Content = content;
        content.Update(ui);

        var scope = ui.Enter(content, file, line);
        ui.GroupName = title;
        ui.RowName = null;
        return scope.WithOuter(1);
    }
}
