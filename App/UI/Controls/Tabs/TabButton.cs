using System.Drawing;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;
using ValveResourceFormat.UI.Text;

namespace ValveResourceFormat.UI.Controls;

/// <summary>One tab in a <see cref="TabStrip"/>, with icon, title and close button inside. <see cref="SlidingRow"/> moves the picture to a new place in a transition.</summary>
internal sealed class TabButton : Control
{
    /// <summary>Largest width in pixels at 100% scale.</summary>
    private const int LargestWidth = 200;

    /// <summary>Layout of a tab, whose height comes from the icon and the title.</summary>
    public static readonly LayoutStyle Style = new()
    {
        Arrangement = Arrangement.Row,
        Height = Sizing.Grow,
        Padding = new Edges(Theme.SmallSpacing),
        Gap = Theme.SmallSpacing,
        AlignY = Alignment.Center,
    };

    private ItemText? Title;

    private TabStrip Strip => (TabStrip)Container!;

    private TabBarBackground Bar => Strip.Bar;

    /// <summary>Tab of the caller, or null once the build has left out the tab.</summary>
    public ITabItem? Tab => (ITabItem?)Parent!.Item;

    /// <summary>Close button, or null for a pinned tab.</summary>
    public ItemCloseButton? CloseButton { get; private set; }

    /// <summary>Whether the context menu of the tab is open, which keeps the highlight.</summary>
    public bool HasMenu { get; set; }

    /// <summary>Whether the user selected the tab with the mouse. True only in the build with that input.</summary>
    public bool IsChosen { get; private set; }

    /// <summary>Whether the user dropped the tab at <see cref="TabStrip.DropIndex"/>. True only in the build with that input.</summary>
    public bool IsDropped { get; private set; }

    /// <summary>Whether the user closed the tab, but not with the close button. True only in the build with that input.</summary>
    public bool IsClosed { get; private set; }

    /// <summary>Whether the tab was removed from the bar, and is built only until the picture has closed the gap.</summary>
    public bool IsRemoved { get; set; }

    public override bool IsPictureOnly => IsRemoved;

    /// <summary>Whether the picture has shown the tab yet.</summary>
    public bool HasPicture { get; set; }

    /// <summary>Whether the tab is new and still grows to the full width, which uncovers the content.</summary>
    public bool IsGrowing { get; set; }

    /// <summary>Whether the transition that shrinks the removed tab has started.</summary>
    public bool IsLeaving { get; set; }

    /// <summary>Place in the picture at the start of the transition.</summary>
    public Rectangle Start { get; set; }

    /// <summary>Place in the picture at the end of the transition.</summary>
    public Rectangle Target { get; set; }

    /// <summary>Place in the last picture.</summary>
    public Rectangle Shown { get; private set; }

    public override Rectangle PicturePlace => Shown;

    /// <summary>Width of the content in the picture. A tab that opens meanwhile can make the full width smaller than the shown one.</summary>
    public override int PictureContentWidth => IsGrowing ? Math.Max(Target.Width, Shown.Width) : Shown.Width;

    /// <summary>Wait before the spinner shows.</summary>
    private BuildDelay Delay;

    private Fade Highlight;

    /// <summary>Highlight of <see cref="CloseButton"/>.</summary>
    private Fade CloseHighlight;

    private bool IsHovered => HasMenu || Look.IsHoveredOrPressed || IsCloseButtonHovered;

    private bool IsCloseButtonHovered => CloseButton is { Look.IsHoveredOrPressed: true };

    private bool IsDragged => Strip.Dragged == this;

    /// <summary>Whether the tab has another background than the bar.</summary>
    private bool HasShape => IsSelected || IsHovered;

    /// <summary>Whether separators show at the sides. Not for a removed tab, whose separators would come close to the others.</summary>
    public bool HasSeparators => !HasShape && !IsRemoved;

    /// <summary>Path of the file, unless the whole title shows and says the same.</summary>
    protected override ReadOnlySpan<char> HiddenText
    {
        get
        {
            var showsPath = Tab!.Path == Tab.Title && !Title!.IsHidden && !IsCut;
            return showsPath ? default : Tab.Path;
        }
    }

    public override bool TakesFocus => false;

    /// <summary>Whether the lower corners and a dragged tab lie over the neighbours.</summary>
    public override bool IsRaised => IsSelected || IsDragged;

    public override bool IsInteractive => true;

    public override bool TakesButton(MouseButton button) => true;

    public override int? WantedWidth => Bar.HoldsWidths ? Place.Width : Scale.ToPixels(LargestWidth);

    /// <summary>
    /// Adds a tab with icon, title and close button. A narrow tab hides the close button first and then the title.
    /// A narrow selected tab keeps the close button, and hides the title first and then the icon. A pinned tab has no close button.
    /// </summary>
    public static TabButton Add(Ui ui, ITabItem item, bool isSelected, string file, int line)
    {
        var tab = ui.Add<TabButton>(Role.Tab, item.Title, file, line, Style);
        tab.IsSelected = isSelected;

        var keepsCloseButton = isSelected && !item.IsPinned;
        var iconOrder = keepsCloseButton ? 2 : 0;
        var titleOrder = keepsCloseButton ? 1 : 2;
        var closeButtonOrder = keepsCloseButton ? 0 : 1;

        using (ui.Enter(tab, file, line))
        {
            if (tab.ShowsSpinner(ui))
            {
                ItemSpinner.Add(ui, new LayoutStyle { HideOrder = iconOrder });
            }
            else
            {
                ItemIcon.Add(ui, item.Icon, Theme.IconSize, new LayoutStyle { HideOrder = iconOrder });
            }

            tab.Title = ItemText.Add(ui, item.Title, TextSize.Normal, new LayoutStyle { Width = Sizing.Grow, HideOrder = titleOrder });

            if (!item.IsPinned)
            {
                // Puts the title in front of the name of the close button for automation
                ui.RowName = item.Title;
                tab.CloseButton = ItemCloseButton.Add(ui, new LayoutStyle { HideOrder = closeButtonOrder, MovesToEndX = true }, file, line);
            }
        }

        return tab;
    }

    /// <summary>Whether the content has loaded for a moment already. Requests a frame for that time.</summary>
    private bool ShowsSpinner(Ui ui)
    {
        if (!Tab!.IsLoading)
        {
            Delay = default;
            return false;
        }

        return Delay.HasPassed(ui);
    }

    /// <summary>Moves the picture between <see cref="Start"/> and <see cref="Target"/>.</summary>
    /// <param name="rest">Part of the way that is left, from <see cref="Transition.GetRest"/>.</param>
    public void Slide(float rest)
    {
        // Round only the distance, which is the same for both edges of a gap
        var left = Target.Left + (int)MathF.Round((Start.Left - Target.Left) * rest);
        var right = Target.Right + (int)MathF.Round((Start.Right - Target.Right) * rest);

        Shown = Rectangle.FromLTRB(left, Target.Top, right, Target.Bottom);
        IsGrowing &= rest > 0 && !IsRemoved;
    }

    public override bool OnInput(Ui ui, in InputEvent input)
    {
        switch (input.Kind)
        {
            case InputKind.ButtonPressed:
                IsChosen = input.Button == MouseButton.Left;
                Strip.Press(this, input);
                return true;

            case InputKind.PointerMoved:
                return Strip.Drag(ui, this, input.Position.X);

            case InputKind.ButtonReleased when IsDragged:
                Strip.EndDrag();
                IsDropped = true;
                return true;

            case InputKind.KeyPressed when IsDragged:
                // Only Escape comes here
                Strip.EndDrag();
                return true;

            default:
                return false;
        }
    }

    public override void OnClick(Ui ui, in InputEvent input)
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

    private void OpenMenu(Rectangle anchor, bool isByKey)
        => Page!.OpenMenu(Bar, anchor, isByKey, new TabBarMenu<ITabItem>(Tab!, HasLeft: Position > Strip.PinnedCount + 1, HasRight: Position < Total));

    public override bool OnAction(Ui ui, ControlAction action, string? value)
    {
        if (action == ControlAction.Menu)
        {
            OpenMenu();
            return true;
        }

        IsChosen = action == ControlAction.Select;
        IsClosed = action == ControlAction.Close && CloseButton != null;
        return IsChosen || IsClosed;
    }

    public override void ClearResult()
    {
        IsChosen = false;
        IsClosed = false;
        IsDropped = false;
    }

    public override void Animate(Ui ui)
    {
        Highlight.Update(ui, IsHovered);
        CloseHighlight.Update(ui, IsCloseButtonHovered);
    }

    public override void Draw(Painter painter)
    {
        var theme = Theme.Current;
        var circleColor = IsSelected ? theme.SelectedTabCloseButton : theme.HoveredTabCloseButton;

        Title!.IsSoft = !HasShape;

        if (CloseButton != null)
        {
            CloseButton.IsSoft = !HasShape;
            CloseButton.CircleColor = CloseHighlight.Apply(circleColor);
        }

        if (IsSelected)
        {
            painter.TabShape(Place, theme.AppMiddle, Theme.LargeRadius);
        }
        else if (Highlight.Strength > 0)
        {
            var spaceBelow = Scale.ToPixels(Theme.ThinSpacing);
            var shape = Place with { Height = Place.Height - spaceBelow };
            painter.Box(shape, Highlight.Apply(theme.HoverAccent), Theme.LargeRadius);
            painter.Border(shape, Highlight.Apply(theme.Accent), radius: Theme.LargeRadius);
        }

        if (IsSelected && Bar.Look.HasFocusRing)
        {
            painter.TabBorder(Place, theme.FocusedFrameLine, Theme.LargeRadius);
        }
    }
}
