using System.Drawing;
using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Bar with tabs that share the width, in the look of a browser.</summary>
public static class TabBarControl
{
    // Sizes in pixels at 100% scale
    private const int LargestTabWidth = 200;

    /// <summary>Space between two tabs, an odd number for the thin separator in the middle.</summary>
    private const int Gap = 3;

    private const int ArrowSize = 21;
    private const int ArrowMarkSize = 8;

    /// <summary>Layout of a tab, whose height comes from the icon and the title.</summary>
    private static readonly LayoutStyle TabStyle = new()
    {
        Arrangement = Arrangement.Row,
        Height = Sizing.Grow,
        Padding = new Edges(Theme.SmallSpacing),
        Gap = Theme.SmallSpacing,
        AlignY = Alignment.Center,
    };

    /// <summary>Tab that the context menu was opened for, with the position at that time.</summary>
    private sealed record MenuTarget(ITabItem Tab, int Position, int Total);

    /// <summary>Background of all tabs, with the arrow buttons that scroll them. Has the focus for all tabs.</summary>
    private sealed class Bar : Control
    {
        private enum Arrow
        {
            None,
            Left,
            Right,
        }

        /// <summary>Tabs of the current build, from left to right.</summary>
        public List<TabButton> Tabs { get; } = [];

        public Scale Scale { get; private set; }

        /// <summary>Pointer position in pixels of the window, or null.</summary>
        public Point? Pointer { get; private set; }

        /// <summary>Index of the tab that a key selected, or null. Set only for the build that returns the result.</summary>
        public int? KeyTarget { get; private set; }

        /// <summary>
        /// Whether the tabs keep their widths and places after a click on a close button.
        /// The next close button is under the pointer then. Ends when the pointer leaves the bar, and with a click on an arrow button.
        /// </summary>
        public bool HoldsWidths { get; set; }

        /// <summary>Distance in pixels that the tabs are scrolled to the left.</summary>
        private int Offset;

        /// <summary>Distance in pixels between two tabs that don't fit all, and so have the smallest width.</summary>
        private int ScrollStep;

        /// <summary>Width in pixels that shows tabs, without the arrow buttons.</summary>
        private int VisibleWidth;

        /// <summary>Selected tab of the last layout. Another one is scrolled into view.</summary>
        private TabButton? ShownTab;

        /// <summary>Whether the arrow buttons show, because the tabs don't fit at their smallest width.</summary>
        private bool HasArrows;

        private Arrow PressedArrow;

        /// <summary>Clip rectangle of the selected tab. Begins left of the bar while the tabs are not scrolled.</summary>
        public Rectangle SelectedClip
        {
            get
            {
                var left = Place.X;

                if (Offset == 0)
                {
                    // Space for the lower left corner of the first tab
                    left += Scale.ToPixels(Theme.ThinSpacing) - Scale.ToPixels(Theme.LargeRadius);
                }

                return Rectangle.Intersect(Clip, Rectangle.FromLTRB(left, Place.Top, Place.X + VisibleWidth, Place.Bottom));
            }
        }

        /// <summary>Tabs with the space between them, and the arrow buttons. The free part behind is left to the title bar.</summary>
        public override Rectangle PointerPlace
        {
            get
            {
                if (HasArrows)
                {
                    return Place;
                }

                var right = Tabs.Count == 0 ? Place.X : Tabs[^1].Place.Right;
                return Place with { Width = right - Place.X };
            }
        }

        /// <summary>Index of the selected tab, or -1 without tabs.</summary>
        private int SelectedIndex => Tabs.FindIndex(static tab => tab.IsSelected);

        public override bool TakesFocus => Tabs.Count > 0;

        public override Control FocusedPart => Tabs[SelectedIndex];

        public override bool TakesFocusOnPress => false;

        public override PointerShape PointerShape => PointerShape.Arrow;

        /// <summary>Clears the tabs for a new build.</summary>
        public void Begin(Ui ui)
        {
            Tabs.Clear();
            Pointer = ui.Pointer;

            if (Scale != ui.Scale || Pointer is not { } position || !Place.Contains(position))
            {
                HoldsWidths = false;
            }

            Scale = ui.Scale;
        }

        /// <summary>Scrolls to the selected tab after a change of the selection or the visible width. Tabs that don't fit all have the smallest width.</summary>
        public override ContentSlide Slide(int contentWidth)
        {
            var arrowsWidth = Scale.ToPixels(ArrowSize) * 2 + Scale.ToPixels(Theme.ThinSpacing) * 3;

            // Space right of a scrolled tab for the lower corner that curves outwards
            var cornerWidth = Scale.ToPixels(Theme.LargeRadius);
            var spaceAtTheEnds = Scale.ToPixels(Theme.ThinSpacing);
            var gap = Scale.ToPixels(Gap);

            var lastVisibleWidth = VisibleWidth;
            var selected = SelectedIndex;
            var selectedTab = selected < 0 ? null : Tabs[selected];

            // Tabs that keep their places can still be scrolled, also when the rest would fit
            var keepsArrows = HasArrows && HoldsWidths && Tabs.Count > 0;

            HasArrows = contentWidth > Place.Width || keepsArrows;
            VisibleWidth = HasArrows ? Place.Width - arrowsWidth : Place.Width;
            ScrollStep = Tabs.Count == 0 ? 0 : (contentWidth - spaceAtTheEnds * 2 + gap) / Tabs.Count;

            if (HasArrows && (selectedTab != ShownTab || VisibleWidth != lastVisibleWidth))
            {
                var left = selected * ScrollStep;
                var right = left + spaceAtTheEnds + ScrollStep - gap + cornerWidth;

                Offset = Math.Min(Math.Max(Offset, right - VisibleWidth), left);
            }

            if (!HasArrows)
            {
                Offset = 0;
            }
            else if (!HoldsWidths)
            {
                var end = contentWidth - spaceAtTheEnds + cornerWidth;

                Offset = Math.Clamp(Offset, 0, end - VisibleWidth);
            }

            ShownTab = selectedTab;
            return new ContentSlide(Offset, VisibleWidth);
        }

        public override void Draw(Painter painter)
        {
            painter.Box(Place, Theme.Current.App);

            if (HasArrows)
            {
                DrawArrow(painter, Arrow.Left);
                DrawArrow(painter, Arrow.Right);
            }

            painter.ClipTo(Place with { Width = VisibleWidth });

            for (var i = 1; i < Tabs.Count; i++)
            {
                if (Tabs[i - 1].HasShape || Tabs[i].HasShape)
                {
                    continue;
                }

                var left = Tabs[i - 1].Place.Right;
                var middle = left + (Tabs[i].Place.Left - left - painter.LineWidth) / 2;

                painter.Box(new Rectangle(middle, Place.Y + Place.Height / 4, painter.LineWidth, Place.Height / 2), Theme.Current.Border);
            }
        }

        private void DrawArrow(Painter painter, Arrow arrow)
        {
            var place = GetPlace(arrow);
            var isHovered = Look.State != ControlState.Normal && Pointer is { } position && place.Contains(position);
            var state = ControlState.Normal;

            if (isHovered && !IsHeld)
            {
                state = ControlState.Hovered;
            }
            else if (isHovered && PressedArrow == arrow)
            {
                state = ControlState.Pressed;
            }

            painter.ButtonFrame(place, new ControlLook(state));
            painter.Triangle(GetMiddle(place, Scale.ToPixels(ArrowMarkSize)), pointsRight: arrow == Arrow.Right, Theme.Current.Contrast);
        }

        private Rectangle GetPlace(Arrow arrow)
        {
            var size = Scale.ToPixels(ArrowSize);
            var space = Scale.ToPixels(Theme.ThinSpacing);
            var left = Place.X + VisibleWidth + space;

            if (arrow == Arrow.Right)
            {
                left += size + space;
            }

            return new Rectangle(left, Place.Y + (Place.Height - size) / 2, size, size);
        }

        private Arrow FindArrow(Point position)
        {
            if (!HasArrows)
            {
                return Arrow.None;
            }

            if (GetPlace(Arrow.Left).Contains(position))
            {
                return Arrow.Left;
            }

            return GetPlace(Arrow.Right).Contains(position) ? Arrow.Right : Arrow.None;
        }

        public override bool OnInput(Ui ui, in InputEvent input)
        {
            if (input.Kind == InputKind.ButtonPressed)
            {
                PressedArrow = FindArrow(input.Position);
                return true;
            }

            if (input.IsMenuKey)
            {
                if (!input.IsRepeat)
                {
                    Tabs[SelectedIndex].OpenMenu();
                }

                return true;
            }

            if (input is not { Kind: InputKind.KeyPressed, Modifiers: KeyModifiers.None })
            {
                return false;
            }

            KeyTarget = input.Key switch
            {
                Key.Left => (SelectedIndex + Tabs.Count - 1) % Tabs.Count,
                Key.Right => (SelectedIndex + 1) % Tabs.Count,
                Key.Home => 0,
                Key.End => Tabs.Count - 1,
                _ => null,
            };

            if (KeyTarget == null)
            {
                return false;
            }

            ui.Layers.Tooltip.FollowFocus(ui);
            return true;
        }

        /// <summary>Scrolls by one tab after a click on an arrow button.</summary>
        public override void OnClick(in InputEvent input)
        {
            if (PressedArrow == Arrow.None || FindArrow(input.Position) != PressedArrow)
            {
                return;
            }

            // Slide limits the offset again
            HoldsWidths = false;
            Offset += PressedArrow == Arrow.Left ? -ScrollStep : ScrollStep;
        }

        public override void ClearResult()
        {
            base.ClearResult();
            KeyTarget = null;
        }
    }

    /// <summary>One tab in the <see cref="Bar"/>, with icon, title and close button inside.</summary>
    private sealed class TabButton : Control
    {
        public Bar? Bar { get; set; }

        public ITabItem? Item { get; set; }

        public ItemText? Title { get; set; }

        public ItemCloseButton? CloseButton { get; set; }

        /// <summary>Whether the context menu of the tab is open, which keeps the highlight.</summary>
        public bool HasMenu { get; set; }

        /// <summary>Whether the user selected the tab with the mouse. True only in the build with that input.</summary>
        public bool IsChosen { get; private set; }

        /// <summary>Whether the user closed the tab, but not with the close button. True only in the build with that input.</summary>
        public bool IsClosed { get; private set; }

        private bool IsHovered => HasMenu || Look.IsHoveredOrPressed || CloseButton!.Look.IsHoveredOrPressed;

        /// <summary>Whether the tab has another background than the bar. Such a tab has no separators at the sides.</summary>
        public bool HasShape => IsSelected || IsHovered;

        /// <summary>Path of the file, unless the whole title shows and says the same.</summary>
        protected override string? HiddenText
        {
            get
            {
                var showsPath = Item!.Path == Item.Title && !Title!.IsHidden && !IsCut;
                return showsPath ? null : Item.Path;
            }
        }

        public override bool TakesFocus => false;

        public override PointerShape PointerShape => PointerShape.Arrow;

        public override bool TakesButton(MouseButton button) => true;

        public override int? WantedWidth => Bar!.HoldsWidths ? Place.Width : Bar.Scale.ToPixels(LargestTabWidth);

        public override bool OnInput(Ui ui, in InputEvent input)
        {
            if (input.Kind != InputKind.ButtonPressed)
            {
                return false;
            }

            IsChosen = input.Button == MouseButton.Left;
            return true;
        }

        public override void OnClick(in InputEvent input)
        {
            if (input.Button == MouseButton.Right)
            {
                OpenMenu(new Rectangle(input.Position, Size.Empty), isByKey: false);
            }
            else if (input.Button == MouseButton.Middle)
            {
                IsClosed = true;
            }
        }

        /// <summary>Opens the context menu below the tab, for a key.</summary>
        public void OpenMenu() => OpenMenu(Place, isByKey: true);

        private void OpenMenu(Rectangle anchor, bool isByKey) => Page!.OpenMenu(Bar!, anchor, isByKey, new MenuTarget(Item!, Position, Total));

        public override bool OnAction(Ui ui, ControlAction action, string? value)
        {
            if (action == ControlAction.Menu)
            {
                OpenMenu();
                return true;
            }

            IsChosen = action == ControlAction.Select;
            IsClosed = action == ControlAction.Close;
            return IsChosen || IsClosed;
        }

        public override void ClearResult()
        {
            base.ClearResult();
            IsChosen = false;
            IsClosed = false;
        }

        public override void Draw(Painter painter)
        {
            var theme = Theme.Current;
            Title!.IsSoft = !HasShape;
            CloseButton!.IsSoft = !HasShape;
            CloseButton.CircleColor = IsSelected ? theme.SelectedTabCloseButton : theme.HoveredTabCloseButton;

            if (IsSelected)
            {
                painter.ReplaceClip(Bar!.SelectedClip);
                painter.TabShape(Place, theme.AppMiddle, Theme.LargeRadius);
            }
            else if (IsHovered)
            {
                var spaceBelow = Bar!.Scale.ToPixels(Theme.ThinSpacing);
                var shape = Place with { Height = Place.Height - spaceBelow };
                painter.Box(shape, theme.HoverAccent, Theme.LargeRadius);
                painter.Border(shape, theme.Accent, radius: Theme.LargeRadius);
            }

            if (IsSelected && Bar!.Look.HasFocusRing)
            {
                painter.TabBorder(Place, theme.Contrast, Theme.LargeRadius);
            }
        }
    }

    /// <summary>Gets a square in the middle of a place.</summary>
    private static Rectangle GetMiddle(Rectangle place, int size)
        => new(place.X + (place.Width - size) / 2, place.Y + (place.Height - size) / 2, size, size);

    /// <summary>
    /// Shows the tabs beside each other over the whole width. A press selects a tab, and so do the arrow keys while the bar has the focus.
    /// The caller changes the tabs according to the result, and builds the context menu of a tab.
    /// </summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="name">Name for automation.</param>
    /// <param name="tabs">Tabs from left to right.</param>
    /// <param name="selected">Selected tab, or null without tabs.</param>
    public static TabBarResult<T> TabBar<T>(this Ui ui, string name, IReadOnlyList<T> tabs, T? selected, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
        where T : class, ITabItem
    {
        var bar = ui.Add<Bar>(Role.TabList, name, file, line, new LayoutStyle
        {
            Arrangement = Arrangement.Row,
            Width = Sizing.Grow,
            Height = new Sizing(Grows: false, FitsContent: true),
            Padding = new Edges(Theme.ThinSpacing, 0, Theme.ThinSpacing, 0),
            Gap = Gap,
            SlidesX = true,
        });

        bar.Begin(ui);

        T? chosen = null;
        T? closed = null;
        TabBarMenu<T>? menu = null;

        if (ui.GetMenu(bar)?.Target is MenuTarget target)
        {
            menu = new TabBarMenu<T>((T)target.Tab, target.Position, target.Total);
        }

        using (ui.Enter(bar, file, line))
        {
            for (var i = 0; i < tabs.Count; i++)
            {
                var item = tabs[i];

                using (ui.Item(item, file, line))
                {
                    var tab = AddTab(ui, bar, item, item == selected, file, line);
                    tab.HasMenu = item == menu?.Tab;
                    tab.Position = i + 1;
                    tab.Total = tabs.Count;

                    if (tab.Place.IsEmpty)
                    {
                        // A new tab has no width to keep
                        bar.HoldsWidths = false;
                    }

                    if (tab.IsChosen || i == bar.KeyTarget)
                    {
                        chosen = item;
                    }

                    if (tab.IsClosed)
                    {
                        closed = item;
                    }

                    if (tab.CloseButton!.IsClicked)
                    {
                        closed = item;
                        bar.HoldsWidths = true;
                    }
                }
            }

            if (tabs.Count == 0)
            {
                // Empty tab that keeps the height of the bar
                using (ui.OpenContainer(TabStyle, file, line))
                {
                    ItemIcon.Add(ui, icon: null, Theme.IconSize);
                }
            }
        }

        return new TabBarResult<T>(chosen, closed, IsByKey: bar.KeyTarget != null, menu);
    }

    /// <summary>
    /// Adds a tab with icon, title and close button. A narrow tab hides the close button first and then the title.
    /// A narrow selected tab keeps the close button, and hides the title first and then the icon.
    /// </summary>
    private static TabButton AddTab(Ui ui, Bar bar, ITabItem item, bool isSelected, string file, int line)
    {
        var tab = ui.Add<TabButton>(Role.Tab, item.Title, file, line, TabStyle);
        tab.Bar = bar;
        tab.Item = item;
        tab.IsSelected = isSelected;
        bar.Tabs.Add(tab);

        var iconOrder = isSelected ? 2 : 0;
        var titleOrder = isSelected ? 1 : 2;
        var closeButtonOrder = isSelected ? 0 : 1;

        using (ui.Enter(tab, file, line))
        {
            ItemIcon.Add(ui, item.Icon, Theme.IconSize, new LayoutStyle { HideOrder = iconOrder });
            tab.Title = ItemText.Add(ui, item.Title, TextSize.Normal, new LayoutStyle { Width = Sizing.Grow, HideOrder = titleOrder });

            // Puts the title in front of the name of the close button for automation
            ui.RowName = item.Title;
            tab.CloseButton = ItemCloseButton.Add(ui, new LayoutStyle { HideOrder = closeButtonOrder, MovesToEndX = true });
        }

        return tab;
    }
}
