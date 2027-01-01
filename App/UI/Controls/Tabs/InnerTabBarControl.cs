using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Bar with the tabs inside of a file, which wraps to more rows.</summary>
public static class InnerTabBarControl
{
    /// <summary>Background of the tabs, which has the focus for all of them.</summary>
    private sealed class Bar : ChoiceGroup<TabButton>
    {
        public static readonly LayoutStyle Style = new()
        {
            Arrangement = Arrangement.WrappingRow,
            Width = Sizing.Grow,
            Padding = new Edges(Theme.ThinSpacing, Theme.ThinSpacing, Theme.ThinSpacing, 0),
        };

        /// <summary>Paints the separators between the tabs of each row.</summary>
        public override void Draw(Painter painter)
        {
            for (var i = 1; i < Parts.Count; i++)
            {
                var previous = Parts[i - 1];
                var next = Parts[i];
                var isWrapped = previous.Place.Y != next.Place.Y;

                if (isWrapped || previous.HasShape || next.HasShape)
                {
                    continue;
                }

                painter.TabSeparator(next.Place, previous.Place.Right, next.Place.Left);
            }
        }
    }

    /// <summary>One tab with a title.</summary>
    private sealed class TabButton : Control
    {
        /// <summary>Height of the line below the selected tab, in pixels at 100% scale.</summary>
        private const int LineHeight = 3;

        public static readonly LayoutStyle Style = new() { Padding = new Edges(Theme.Spacing) };

        private Fade Highlight;

        private Bar Bar => (Bar)Container!;

        public ItemText? Title { get; set; }

        /// <summary>Whether the user selected the tab with the mouse. True only in the build with that input.</summary>
        public bool IsChosen { get; private set; }

        /// <summary>Whether the tab has another background than the bar.</summary>
        public bool HasShape => IsSelected || Look.IsHoveredOrPressed;

        public override bool TakesFocus => false;

        public override bool IsInteractive => true;

        public override bool OnInput(Ui ui, in InputEvent input)
        {
            if (input.Kind != InputKind.ButtonPressed)
            {
                return false;
            }

            IsChosen = true;
            return true;
        }

        public override bool OnAction(Ui ui, ControlAction action, string? value)
        {
            IsChosen = action == ControlAction.Select;
            return IsChosen;
        }

        public override void ClearResult() => IsChosen = false;

        public override void Animate(Ui ui) => Highlight.Update(ui, Look.IsHoveredOrPressed);

        public override void Draw(Painter painter)
        {
            var theme = Theme.Current;
            Title!.IsSoft = !HasShape;

            if (IsSelected)
            {
                var lineHeight = painter.Scale.ToPixels(LineHeight);
                painter.Box(Place, theme.AppSoft);
                painter.Box(Place with { Y = Place.Bottom - lineHeight, Height = lineHeight }, theme.Accent);
            }
            else if (Highlight.Strength > 0)
            {
                painter.Box(Place, Highlight.Apply(theme.HoverAccent));
                painter.Border(Place, Highlight.Apply(theme.Accent));
            }

            if (IsSelected && Bar.Look.HasFocusRing)
            {
                painter.Border(Place, theme.FocusedFrameLine);
            }
        }
    }

    /// <summary>
    /// Shows the tabs beside each other, and wraps those that don't fit to the next row.
    /// A press selects a tab, and so do the arrow keys while the bar has the focus.
    /// </summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="name">Name for automation.</param>
    /// <param name="tabs">Tabs in reading order, at least one.</param>
    /// <param name="selected">Selected tab.</param>
    public static InnerTabBarResult<T> InnerTabBar<T>(this Ui ui, string name, IReadOnlyList<T> tabs, T selected, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
        where T : class, IInnerTabItem
    {
        var bar = ui.Add<Bar>(Role.TabList, name, file, line, Bar.Style);
        T? chosen = null;

        bar.Parts.Clear();

        using (ui.Enter(bar, file, line))
        {
            for (var i = 0; i < tabs.Count; i++)
            {
                var item = tabs[i];

                using (ui.Item(item, file, line))
                {
                    var tab = ui.Add<TabButton>(Role.Tab, item.Title, file, line, TabButton.Style);
                    bar.Parts.Add(tab);
                    tab.IsSelected = item == selected;
                    tab.Position = i + 1;
                    tab.Total = tabs.Count;

                    using (ui.Enter(tab, file, line))
                    {
                        tab.Title = ItemText.Add(ui, item.Title, TextSize.Normal);
                    }

                    if (tab.IsChosen || i == bar.KeyTarget)
                    {
                        chosen = item;
                    }
                }
            }
        }

        return new InnerTabBarResult<T>(chosen, IsByKey: bar.KeyTarget != null);
    }
}
