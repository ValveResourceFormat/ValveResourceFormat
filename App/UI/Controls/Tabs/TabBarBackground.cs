using System.Drawing;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Background of the tabs and buttons in a <see cref="TabBarControl"/>. Has the focus for all tabs.</summary>
internal sealed class TabBarBackground : TabListControl<TabButton>
{
    public TabStrip? Strip { get; set; }

    public TabArrowButton? LeftArrow { get; set; }

    public TabArrowButton? RightArrow { get; set; }

    public TabPlusButton? PlusButton { get; set; }

    /// <summary>Scale of the last build.</summary>
    private Scale LastScale;

    /// <summary>Whether the tabs keep their widths and places after a click on a close button. The next one is under the pointer then.</summary>
    public bool HoldsWidths { get; set; }

    /// <summary>Whether the last layout showed the arrow buttons.</summary>
    public bool HasArrows => LeftArrow is { Place.IsEmpty: false };

    /// <summary>Tabs with the space between them, and the arrow buttons. The free part at both sides is left to the title bar.</summary>
    public override Rectangle PointerPlace
    {
        get
        {
            if (HasArrows)
            {
                return ContentPlace;
            }

            if (Tabs.Count == 0)
            {
                return Rectangle.Empty;
            }

            return Rectangle.FromLTRB(Tabs[0].Place.Left, Place.Top, Tabs[^1].Place.Right, Place.Bottom);
        }
    }

    /// <summary>Clears the tabs for a new build.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="count">Number of tabs in the new build.</param>
    public void Begin(Ui ui, int count)
    {
        var isPointerInside = ui.Pointer is { } position && Place.Contains(position);

        // A new tab has no width to keep
        if (LastScale != Scale || !isPointerInside || count == 0 || count > Tabs.Count)
        {
            HoldsWidths = false;
        }

        Tabs.Clear();
        LastScale = Scale;
    }

    /// <summary>Scrolls by one tab after a click on an arrow button.</summary>
    /// <inheritdoc cref="TabStrip.Scroll"/>
    public void Scroll(int direction)
    {
        HoldsWidths = false;
        Strip!.Scroll(direction);
    }

    public override void Draw(Painter painter) => painter.Box(Place, Theme.Current.App);

    public override bool OnInput(Ui ui, in InputEvent input)
    {
        if (!IsFocused)
        {
            // Ignore a key that the focused PlusButton has not used
            return false;
        }

        if (input.IsMenuKey)
        {
            if (!input.IsRepeat)
            {
                Tabs[SelectedIndex].OpenMenu();
            }

            return true;
        }

        return base.OnInput(ui, input);
    }
}
