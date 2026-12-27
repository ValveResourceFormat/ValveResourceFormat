using System.Drawing;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.UI.Core;

/// <summary>Control that keeps state between builds. Controls with more state or a custom look are derived classes.</summary>
internal class Control : Node
{
    public Role Role { get; set; }

    /// <summary>Name for automation and screen readers, which some controls also show.</summary>
    public virtual string Name { get; set; } = string.Empty;

    /// <summary>Page that contains the control. Null only before <see cref="Ui.Add"/>.</summary>
    public Page? Page { get; set; }

    /// <summary>Index of the control in the <see cref="Layout"/> of the current build.</summary>
    public int Element { get; set; }

    public bool IsEnabled { get; set; }

    /// <summary>Text from <see cref="Ui.Disable"/> that says why the interactive control is disabled, or null.</summary>
    public string? DisabledReason { get; set; }

    /// <summary>
    /// Whether <see cref="Ui.Hide"/> or a row that is too narrow hides the control, which is then neither placed nor painted.
    /// For the row, known only after the layout, see <see cref="LayoutStyle.HideOrder"/>.
    /// </summary>
    public bool IsHidden { get; set; }

    /// <summary>Whether the control is in a popup, and so painted above all controls that are not.</summary>
    public bool IsInPopup { get; set; }

    /// <summary>Title of the innermost group around the control, or null.</summary>
    public string? GroupName { get; set; }

    /// <summary>Visible name of the row around the control, or null.</summary>
    public string? RowName { get; set; }

    /// <summary>Value for automation and screen readers, or null for a control without one.</summary>
    public virtual string? Value => null;

    /// <summary>Text of the key that does the same as the control, or null.</summary>
    public virtual string? ShortcutText => null;

    /// <summary>Letter in upper case that presses the control in a menu or the menu bar, or null.</summary>
    public char? AccessKey { get; set; }

    /// <summary>Whether the control is an item of the menu bar that opens a menu.</summary>
    public virtual bool OpensPopup => false;

    /// <summary>Whether the control takes the pointer.</summary>
    public bool IsInteractive => Role is Role.Button or Role.TextField or Role.TabList or Role.Tab or Role.Menu or Role.MenuItem or Role.ScrollArea;

    /// <summary>Whether <see cref="Painter"/> has cut a text of the control with "...".</summary>
    public bool IsCut { get; set; }

    /// <summary>Text that the control doesn't show completely, or null. A control that shows only an icon returns <see cref="Name"/>.</summary>
    protected virtual string? HiddenText => IsCut ? Name : null;

    /// <summary>Text for the <see cref="Tooltip"/>, or an empty text for none.</summary>
    public string TooltipText => DisabledReason ?? HiddenText ?? string.Empty;

    /// <summary>Whether the control is the selected one of several, such as a tab.</summary>
    public bool IsSelected { get; set; }

    /// <summary>Position among several, such as the tabs of a bar, from 1 on. 0 for a single control.</summary>
    public int Position { get; set; }

    /// <summary>Number of controls that <see cref="Position"/> counts, or 0 for a single control.</summary>
    public int Total { get; set; }

    /// <summary>Whether Tab and automation can move the focus to the control.</summary>
    public virtual bool TakesFocus => IsInteractive;

    /// <summary>Part that shows the focus of the control, such as the selected tab of a bar.</summary>
    public virtual Control FocusedPart => this;

    /// <summary>Whether a mouse press moves the focus to the control.</summary>
    public virtual bool TakesFocusOnPress => TakesFocus;

    /// <summary>Whether the control is a part of the interactive one around, such as the close button of a tab.</summary>
    public virtual bool IsPartOfParent => false;

    /// <summary>Whether the control reacts to a press of a mouse button.</summary>
    public virtual bool TakesButton(MouseButton button) => button == MouseButton.Left;

    /// <summary>Whether the control has the focus, also while the window is inactive.</summary>
    public bool IsFocused { get; set; }

    /// <summary>Whether a mouse button was pressed on the control and is still held.</summary>
    public bool IsHeld { get; set; }

    /// <summary>Whether the control is <see cref="Layers.Chosen"/>, which can also be a disabled item.</summary>
    public bool IsChosenItem { get; set; }

    /// <summary>Whether a click or a key pressed the control. True only in the build with that input.</summary>
    public bool IsClicked { get; set; }

    /// <summary>Look for <see cref="Draw"/>.</summary>
    public ControlLook Look { get; set; }

    /// <summary>Look from <see cref="Ui.NextLooks"/>, or null to follow the input.</summary>
    public ControlLook? FixedLook { get; set; }

    /// <summary>Place in pixels of the window, from the last painted build.</summary>
    public Rectangle Place { get; private set; }

    /// <summary><see cref="Place"/> without the padding of the <see cref="LayoutStyle"/>.</summary>
    public Rectangle ContentPlace { get; private set; }

    /// <summary>Part of <see cref="Place"/> that takes the pointer.</summary>
    public virtual Rectangle PointerPlace => Place;

    /// <summary>Part that the platform finds at the control, for a control in the title bar.</summary>
    public virtual TitleBarPart TitleBarPart => TitleBarPart.Control;

    /// <summary>Clip rectangle in pixels of the window, from the last painted build.</summary>
    public Rectangle Clip { get; private set; }

    /// <summary>Shape of the pointer over the enabled control.</summary>
    public virtual PointerShape PointerShape => PointerShape.Hand;

    /// <summary>Whether a drag goes on outside of the control, such as the selection of a text.</summary>
    public virtual bool DragsOutside => false;

    /// <summary>Place of the caret in pixels of the window, or null for a control that takes no text.</summary>
    public virtual Rectangle? CaretPlace => null;

    /// <summary>
    /// Measures the content of a control without children.
    /// Called for the width without a limit, and for the height at the final width. A scrollbar that has to be added repeats both.
    /// </summary>
    /// <param name="width">Largest width in pixels, or <see cref="int.MaxValue"/> without a limit.</param>
    public virtual Measurement Measure(int width) => default;

    /// <summary>Width in pixels that replaces the one of the content, or null. The control never grows, but still shrinks when the row is too narrow.</summary>
    public virtual int? WantedWidth => null;

    /// <summary>
    /// Slides the content of a control with <see cref="LayoutStyle.SlidesX"/>.
    /// Called once <see cref="Place"/> and the widths of all children are known.
    /// </summary>
    /// <param name="contentWidth">Width of all children in pixels, gaps and padding included.</param>
    public virtual ContentSlide Slide(int contentWidth) => new(0, Place.Width);

    /// <summary>
    /// Scrolls the content of a control with <see cref="LayoutStyle.ScrollsY"/>.
    /// Called once <see cref="Place"/> and the heights of all children are known.
    /// </summary>
    /// <param name="contentHeight">Height of all children in pixels, gaps included.</param>
    /// <returns>Distance in pixels that the content moves up.</returns>
    public virtual int ScrollContent(int contentHeight) => 0;

    /// <summary>Sets <see cref="IsCut"/> after <see cref="Painter"/> has cut a text. A part of a control, such as the title of a tab, calls the parent instead.</summary>
    public virtual void OnTextCut() => IsCut = true;

    /// <summary>Paints the control at <see cref="Place"/>, before the controls inside.</summary>
    public virtual void Draw(Painter painter)
    {
    }

    /// <summary>
    /// Handles keys and texts for the focused control, and presses and drags with a mouse button that the control takes.
    /// Also called when the control gains or loses the focus, and for keys that a focused control inside doesn't use.
    /// Only a <see cref="ScrollArea"/> gets the wheel.
    /// </summary>
    /// <returns>Whether the control used the input, which then has no other effect.</returns>
    public virtual bool OnInput(Ui ui, in InputEvent input) => false;

    /// <summary>Calls <see cref="OnInput"/>. An error goes to <see cref="Page"/>, and counts as an unused input.</summary>
    public bool Send(Ui ui, in InputEvent input)
    {
        try
        {
            return OnInput(ui, input);
        }
        catch (Exception e) when (Page!.TryHandle(e))
        {
            return false;
        }
    }

    /// <summary>Handles the release of a mouse button on the control. The press was on the same control, or was dragged to an item of a menu.</summary>
    public virtual void OnClick(in InputEvent input) => IsClicked = true;

    /// <summary>Handles an action other than <see cref="ControlAction.Focus"/>, with the same result as the input of a user.</summary>
    /// <param name="ui">Builder of the window.</param>
    /// <param name="action">Action to perform.</param>
    /// <param name="value">New value for <see cref="ControlAction.Set"/>, or null.</param>
    /// <returns>Whether the control supports the action.</returns>
    public virtual bool OnAction(Ui ui, ControlAction action, string? value) => false;

    /// <summary>Resets the result of the last input, after the build that returned the result.</summary>
    public virtual void ClearResult() => IsClicked = false;

    public void SetPlace(Rectangle place, Rectangle contentPlace, Rectangle clip)
    {
        Place = place;
        ContentPlace = contentPlace;
        Clip = clip;
    }
}
