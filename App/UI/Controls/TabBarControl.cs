using System.Drawing;
using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;
using ValveResourceFormat.UI.Text;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Bar with tabs that share the width, in the look of a browser.</summary>
public static class TabBarControl
{
    // Sizes in pixels at 100% scale
    private const int TabHeight = 32;
    private const int LargestTabWidth = 200;
    private const int SmallestTabWidth = 32;
    private const int Gap = 3;
    private const int SpaceAtTheEnds = 2;
    private const int CornerRadius = 8;
    private const int IconSize = 24;
    private const int IconSpace = 4;
    private const int TitleSpace = 6;
    private const int CloseButtonSize = 18;
    private const int CloseMarkSize = 8;
    private const int CloseButtonSpace = 7;
    private const int ArrowSize = 21;
    private const int ArrowSpace = 2;
    private const int ArrowMarkSize = 8;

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
                    left += Scale.ToPixels(SpaceAtTheEnds) - Scale.ToPixels(CornerRadius);
                }

                return Rectangle.Intersect(Clip, Rectangle.FromLTRB(left, Place.Top, Place.X + VisibleWidth, Place.Bottom));
            }
        }

        /// <summary>Index of the selected tab, or -1 without tabs.</summary>
        private int SelectedIndex => Tabs.FindIndex(static tab => tab.IsSelected);

        public override bool TakesFocus => Tabs.Count > 0;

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
            var arrowsWidth = Scale.ToPixels(ArrowSize) * 2 + Scale.ToPixels(ArrowSpace) * 3;

            // Space right of a scrolled tab for the lower corner that curves outwards
            var cornerWidth = Scale.ToPixels(CornerRadius);

            var lastVisibleWidth = VisibleWidth;
            var selected = SelectedIndex;
            var selectedTab = selected < 0 ? null : Tabs[selected];

            // Tabs that keep their places can still be scrolled, also when the rest would fit
            var keepsArrows = HasArrows && HoldsWidths && Tabs.Count > 0;

            HasArrows = contentWidth > Place.Width || keepsArrows;
            VisibleWidth = HasArrows ? Place.Width - arrowsWidth : Place.Width;

            if (HasArrows && (selectedTab != ShownTab || VisibleWidth != lastVisibleWidth))
            {
                var left = selected * GetScrollStep();
                var right = left + Scale.ToPixels(SpaceAtTheEnds) + Scale.ToPixels(SmallestTabWidth) + cornerWidth;

                Offset = Math.Min(Math.Max(Offset, right - VisibleWidth), left);
            }

            if (!HasArrows)
            {
                Offset = 0;
            }
            else if (!HoldsWidths)
            {
                var end = contentWidth - Scale.ToPixels(SpaceAtTheEnds) + cornerWidth;

                Offset = Math.Clamp(Offset, 0, end - VisibleWidth);
            }

            ShownTab = selectedTab;
            return new ContentSlide(Offset, VisibleWidth);
        }

        /// <summary>Gets the distance in pixels between two tabs that have the smallest width.</summary>
        private int GetScrollStep() => Scale.ToPixels(SmallestTabWidth) + Scale.ToPixels(Gap);

        public override void Draw(Painter painter)
        {
            painter.Box(Place, Theme.Current.App);
            AddToTitleBar(painter);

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

        /// <summary>Adds the place of the tabs and arrow buttons to the title bar. A tab bar further down adds nothing.</summary>
        private void AddToTitleBar(Painter painter)
        {
            var titleBar = painter.TitleBar;

            if (Tabs.Count == 0 || Place.Y >= titleBar.Height)
            {
                return;
            }

            var right = HasArrows ? Place.Right : Tabs[^1].Place.Right;
            var taken = Place with { Width = right - Place.X };

            painter.TitleBar = titleBar with { Tabs = titleBar.Tabs.IsEmpty ? taken : Rectangle.Union(titleBar.Tabs, taken) };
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
            var space = Scale.ToPixels(ArrowSpace);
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

            return KeyTarget != null;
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
            Offset += PressedArrow == Arrow.Left ? -GetScrollStep() : GetScrollStep();
        }

        public override void ClearResult()
        {
            base.ClearResult();
            KeyTarget = null;
        }
    }

    /// <summary>One tab in the <see cref="Bar"/>, with the close button.</summary>
    private sealed class TabButton : Control
    {
        /// <summary>Place of the close button in pixels of the window, or empty for a tab that is too narrow. From the last painted build.</summary>
        private Rectangle CloseButton;

        private bool IsClosePressed;

        public Bar? Bar { get; set; }

        public ITabItem? Item { get; set; }

        /// <summary>Whether the context menu of the tab is open, which keeps the highlight.</summary>
        public bool HasMenu { get; set; }

        public Icon? Icon { get; set; }

        public ShapedText? Title { get; set; }

        /// <summary>Font size in pixels per em.</summary>
        public int FontSize { get; set; }

        /// <summary>Whether the user selected the tab with the mouse. True only in the build with that input.</summary>
        public bool IsChosen { get; private set; }

        /// <summary>Whether the user closed the tab. True only in the build with that input.</summary>
        public bool IsClosed { get; private set; }

        private bool IsUnderPointer => Look.State is ControlState.Hovered or ControlState.Pressed;

        private bool IsHovered => HasMenu || IsUnderPointer;

        /// <summary>Whether the tab has another background than the bar. Such a tab has no separators at the sides.</summary>
        public bool HasShape => IsSelected || IsHovered;

        public override bool TakesFocus => false;

        public override PointerShape PointerShape => PointerShape.Arrow;

        public override bool TakesButton(MouseButton button) => true;

        public override Measurement Measure(int width)
        {
            var scale = Bar!.Scale;
            var largest = Bar.HoldsWidths ? Place.Width : scale.ToPixels(LargestTabWidth);

            return new Measurement(largest, scale.ToPixels(TabHeight), scale.ToPixels(SmallestTabWidth));
        }

        public override bool OnInput(Ui ui, in InputEvent input)
        {
            if (input.Kind != InputKind.ButtonPressed)
            {
                return false;
            }

            // The first press of a double click can select the tab, which then shows the close button under the pointer
            var hasJustSelected = input.IsDoubleClick && !IsClosePressed;

            IsClosePressed = CloseButton.Contains(input.Position) && !hasJustSelected;
            IsChosen = input.Button == MouseButton.Left && !IsClosePressed;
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
            else if (IsClosePressed && CloseButton.Contains(input.Position))
            {
                IsClosed = true;
                Bar!.HoldsWidths = true;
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
            var scale = Bar!.Scale;
            var color = HasShape ? theme.Contrast : theme.ContrastSoft;

            if (IsSelected)
            {
                painter.ReplaceClip(Bar.SelectedClip);
                painter.TabShape(Place, theme.AppMiddle, CornerRadius);
            }
            else if (IsHovered)
            {
                var shape = Place with { Height = Place.Height - scale.ToPixels(2) };
                painter.Box(shape, theme.HoverAccent, CornerRadius);
                painter.Border(shape, theme.Accent, radius: CornerRadius);
            }

            if (IsSelected && Bar.Look.HasFocusRing)
            {
                painter.TabBorder(Place, theme.Contrast, CornerRadius);
            }

            DrawContent(painter, color);
        }

        /// <summary>
        /// Draws icon, title and close button beside each other, as far as they fit.
        /// The selected tab always has the close button, and the others always have the icon.
        /// </summary>
        private void DrawContent(Painter painter, Color color)
        {
            var scale = Bar!.Scale;
            var iconSpace = scale.ToPixels(IconSpace);
            var iconSize = scale.ToPixels(IconSize);
            var closeSize = scale.ToPixels(CloseButtonSize);

            var icon = new Rectangle(Place.X + iconSpace, Place.Y + iconSpace, iconSize, iconSize);
            var closeButton = new Rectangle(Place.Right - scale.ToPixels(CloseButtonSpace) - closeSize, Place.Y + (Place.Height - closeSize) / 2, closeSize, closeSize);
            var titleLeft = icon.Right + scale.ToPixels(TitleSpace);

            var hasCloseButton = IsSelected || painter.ShowsLetter(Title!, FontSize, closeButton.Left - titleLeft);
            var titleRight = hasCloseButton ? closeButton.Left : Place.Right - iconSpace;
            var titleWidth = titleRight - titleLeft;

            if (!hasCloseButton || icon.Right <= closeButton.Left)
            {
                painter.Icon(icon, Icon!);
            }

            if (painter.ShowsLetter(Title!, FontSize, titleWidth))
            {
                var height = Title!.Font.GetLineHeight(FontSize);
                painter.Text(new Rectangle(titleLeft, Place.Y + (Place.Height - height) / 2, titleWidth, height), Title, FontSize, color);
            }

            CloseButton = hasCloseButton ? closeButton : Rectangle.Empty;

            if (hasCloseButton)
            {
                DrawCloseButton(painter, color);
            }
        }

        private void DrawCloseButton(Painter painter, Color color)
        {
            var isHovered = IsUnderPointer && Bar!.Pointer is { } position && CloseButton.Contains(position);

            if (isHovered && (!IsHeld || IsClosePressed))
            {
                var circle = IsSelected ? Theme.Current.SelectedTabCloseButton : Theme.Current.HoveredTabCloseButton;
                painter.Box(CloseButton, circle, CloseButtonSize / 2);
            }

            painter.Cross(GetMiddle(CloseButton, Bar!.Scale.ToPixels(CloseMarkSize)), painter.LineWidth, color);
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
            Height = Sizing.Fixed(TabHeight),
            Padding = new Edges(SpaceAtTheEnds, 0, SpaceAtTheEnds, 0),
            Gap = Gap,
            SlidesX = true,
            IgnoresContent = true,
        });

        bar.Begin(ui);

        var fontSize = ui.Scale.ToFontPixels(Theme.GetFontSize(TextSize.Normal));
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
                    var tab = ui.Add<TabButton>(Role.Tab, item.Title, file, line);

                    tab.Bar = bar;
                    tab.Item = item;
                    tab.HasMenu = item == menu?.Tab;
                    tab.IsSelected = item == selected;
                    tab.Position = i + 1;
                    tab.Total = tabs.Count;
                    tab.Icon = item.Icon;
                    tab.Title = ui.Fonts.Shape(item.Title);
                    tab.FontSize = fontSize;
                    bar.Tabs.Add(tab);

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
                }
            }
        }

        return new TabBarResult<T>(chosen, closed, IsByKey: bar.KeyTarget != null, menu);
    }
}
