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

    /// <summary>Scale of the window in the last build with the control.</summary>
    public Scale Scale { get; set; }

    public bool IsEnabled { get; set; }

    /// <summary>Text from <see cref="Ui.Disable"/> that says why the interactive control is disabled, or null.</summary>
    public string? DisabledReason { get; set; }

    /// <summary>Whether the view or the layout hides the control, which is then neither placed nor painted.</summary>
    public bool IsHidden => IsHiddenByView || IsHiddenByLayout;

    /// <summary>Whether the control is inside of <see cref="Ui.Hide"/>.</summary>
    public bool IsHiddenByView { get; set; }

    /// <summary>Whether the control is inside of <see cref="Ui.Block"/>, where it takes no input.</summary>
    public bool IsBlocked { get; set; }

    /// <summary>Whether the control is inside of <see cref="Ui.Behind"/>, where it has a place and is not painted.</summary>
    public bool IsBehind { get; set; }

    /// <summary>Whether the last layout left out the control, by <see cref="LayoutStyle.HideOrder"/> or <see cref="IsFolded"/>.</summary>
    public bool IsHiddenByLayout { get; set; }

    /// <summary>Whether the layout leaves out the control with everything inside, as the content of a folded group.</summary>
    public bool IsFolded { get; set; }

    /// <summary>Whether the last build folded a control around, before a layout sets <see cref="IsHiddenByLayout"/>. The control takes no input then.</summary>
    public bool IsInFold { get; set; }

    /// <summary>
    /// Height that the picture shows during a transition, as a part of the final one, or null. Above 1 for a tree whose rows close.
    /// The picture then also shows a control that <see cref="IsFolded"/>.
    /// </summary>
    public float? PictureHeightPart { get; set; }

    /// <summary>Whether the control is in a popup, and so painted above all controls that are not.</summary>
    public bool IsInPopup { get; set; }

    /// <summary>Whether the control is in a <see cref="Controls.ToolbarControl.ToolbarPanel"/>, where a click on a button leaves the focus where it is.</summary>
    public bool IsInToolbar { get; set; }

    /// <summary>Dialog around the control, or null for the content of the window.</summary>
    public Dialog? Dialog { get; set; }

    /// <summary>Title of the innermost group around the control, or null.</summary>
    public string? GroupName { get; set; }

    /// <summary>Visible name of the row or column around the control, or null.</summary>
    public string? RowName { get; set; }

    /// <summary>Value for automation and screen readers, or null for a control without one.</summary>
    public virtual string? Value => null;

    /// <summary>Number with its limits for automation and screen readers, or null for a control without one.</summary>
    public virtual NumberInRange? NumberInRange => null;

    /// <summary>Whether a control that folds is open, or null for any other control.</summary>
    public virtual bool? IsExpanded => null;

    /// <summary>Description for automation and screen readers, or null for the text of the tooltip.</summary>
    public virtual string? Description => null;

    /// <summary>Text of the key that does the same as the control, or null.</summary>
    public virtual string? ShortcutText => null;

    /// <summary>Letter in upper case that presses the control, or null. Outside of an open menu only together with Alt.</summary>
    public char? AccessKey { get; set; }

    /// <summary>Whether the control is an item of the menu bar or a dropdown, and opens a popup with the press.</summary>
    public virtual bool OpensPopup => false;

    /// <summary>Called when the popup of the control has closed, whether or not the user chose something.</summary>
    public virtual void OnPopupClosed()
    {
    }

    /// <summary>Whether the control takes the pointer.</summary>
    public virtual bool IsInteractive => false;

    /// <summary>Whether <see cref="Painter"/> has cut a text of the control with "...".</summary>
    public bool IsCut { get; set; }

    /// <summary>Text that the control doesn't show completely, or an empty text. A control that shows only an icon returns <see cref="Name"/>.</summary>
    protected virtual ReadOnlySpan<char> HiddenText => IsCut ? Name : default;

    /// <summary>Text for the <see cref="Tooltip"/>, or an empty text for none.</summary>
    public ReadOnlySpan<char> TooltipText => DisabledReason ?? HiddenText;

    /// <summary>Index of the part under the pointer that <see cref="TooltipText"/> belongs to, such as a row. 0 for a control without parts.</summary>
    public virtual int PointedPart => 0;

    /// <summary>Whether the control is the selected one of several, such as a tab.</summary>
    public bool IsSelected { get; set; }

    /// <summary>Position among several, such as the tabs of a bar, from 1 on. 0 for a single control.</summary>
    public int Position { get; set; }

    /// <summary>Number of controls that <see cref="Position"/> counts, or number of rows in a list. 0 for a single control.</summary>
    public int Total { get; set; }

    /// <summary>Whether Tab and automation can move the focus to the control.</summary>
    public virtual bool TakesFocus => IsInteractive;

    /// <summary>Part that shows the focus of the control, such as the selected tab of a bar.</summary>
    public virtual Control FocusedPart => this;

    /// <summary>Whether a mouse press at a position in pixels of the window moves the focus to the control. A scrollbar never does.</summary>
    public virtual bool TakesFocusAt(Point position) => TakesFocus;

    /// <summary>Whether the control also shows the focus ring after a mouse press, as text fields do.</summary>
    public virtual bool ShowsRingAfterPress => false;

    /// <summary>Whether the control is a part of the interactive one around, such as the close button of a tab.</summary>
    public virtual bool IsPartOfParent => false;

    /// <summary>Whether a press can move the control under the pointer. The second press of a double click then does nothing.</summary>
    public virtual bool MovesUnderPointer => false;

    /// <summary>Whether the control reacts to a press of a mouse button.</summary>
    public virtual bool TakesButton(MouseButton button) => button == MouseButton.Left;

    /// <summary>Whether the control has the focus, also while the window is inactive.</summary>
    public bool IsFocused { get; set; }

    /// <summary>Whether a mouse button was pressed on the control and is still held.</summary>
    public bool IsHeld { get; set; }

    /// <summary>Time of the next <see cref="InputKind.ButtonRepeated"/> while the control is held, or null for a control that doesn't repeat.</summary>
    public virtual TimeSpan? NextRepeat => null;

    /// <summary>Whether the control is <see cref="Layers.Chosen"/>, which can also be a disabled item.</summary>
    public bool IsChosenItem { get; set; }

    /// <summary>Look for <see cref="Draw"/>.</summary>
    public ControlLook Look { get; set; }

    /// <summary>Look from <see cref="Ui.NextLooks"/>, or null to follow the input.</summary>
    public ControlLook? FixedLook { get; set; }

    /// <summary>Place in pixels of the window, from the last painted build. While the control is painted, this is <see cref="PicturePlace"/>.</summary>
    public Rectangle Place { get; private set; }

    /// <summary>Place where the picture shows the control, which differs from <see cref="Place"/> during a transition.</summary>
    public virtual Rectangle PicturePlace => Place;

    /// <summary>Width in pixels for which the content is laid out at <see cref="PicturePlace"/>. The right edge of a narrower place cuts the content.</summary>
    public virtual int PictureContentWidth => PicturePlace.Width;

    /// <summary>Whether the control was removed already, and the picture still shows how it goes away. Takes no input and no space.</summary>
    public virtual bool IsPictureOnly => Parent is Control { IsPictureOnly: true };

    /// <summary>Whether the control is painted above the others beside it.</summary>
    public virtual bool IsRaised => Container is Control { IsRaised: true };

    /// <summary><see cref="Place"/> without the padding of the <see cref="LayoutStyle"/>.</summary>
    public Rectangle ContentPlace { get; private set; }

    /// <summary>Part of <see cref="Place"/> that takes the pointer.</summary>
    public virtual Rectangle PointerPlace => Place;

    /// <summary>Part that the platform finds at the control, for a control in the title bar.</summary>
    public virtual TitleBarPart TitleBarPart => TitleBarPart.Control;

    /// <summary>Clip rectangle in pixels of the window, from the last painted build.</summary>
    public Rectangle Clip { get; private set; }

    /// <summary>Whether the visible part of <see cref="PointerPlace"/> contains a position in pixels of the window.</summary>
    public bool IsAt(Point position) => PointerPlace.Contains(position) && Clip.Contains(position);

    /// <summary>Shape of the pointer over the enabled control.</summary>
    public virtual PointerShape PointerShape => PointerShape.Arrow;

    /// <summary>Whether the wheel scrolls the control, or changes the number.</summary>
    public virtual bool TakesWheel => false;

    /// <summary>Whether the wheel with Ctrl zooms the control, also when it can't scroll.</summary>
    public virtual bool ZoomsByWheel => false;

    /// <summary>Distance in pixels that the content is scrolled down, at the end of a motion.</summary>
    public virtual int ScrollPosition => 0;

    /// <summary>Largest <see cref="ScrollPosition"/>, or 0 when everything fits and for a control that never scrolls.</summary>
    public virtual int ScrollRange => 0;

    /// <summary>Whether a drag goes on outside of the control, such as the selection of a text.</summary>
    public virtual bool DragsOutside => false;

    /// <summary>
    /// Receiver of the input of a viewport, or null for any other control. With a receiver, a press goes on until the last button is released.
    /// Escape goes to the focused control as usual meanwhile.
    /// </summary>
    public virtual IViewportInput? ViewportInput => null;

    /// <summary>Whether the last used key ends the press of a mouse button, as when the picture under the pointer moves.</summary>
    public virtual bool EndsPress => false;

    /// <summary>Place of the caret or selected row in pixels of the window. Null for a control that takes no text.</summary>
    public virtual Rectangle? CaretPlace => null;

    /// <summary>
    /// Whether an unused key only types into the focused control, which gets the text as an input of its own.
    /// No control around and no shortcut gets the key then.
    /// </summary>
    public virtual bool TakesText(in InputEvent key) => CaretPlace != null && key.IsCharacter;

    /// <summary>Place that has to be in view when the control is focused or uses a key, in pixels.</summary>
    public virtual Rectangle PlaceToShow => Place;

    /// <summary>Clears an object that the view passes in each build. The next build can leave out the control, which would keep the object in memory.</summary>
    public virtual void BeforeBuild()
    {
    }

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
    /// <returns>Distance in pixels that the content moves to the left.</returns>
    public virtual int Slide(int contentWidth) => 0;

    /// <summary>
    /// Scrolls the content of a control with <see cref="LayoutStyle.ScrollsY"/>.
    /// Called once <see cref="Place"/> and the heights of all children are known.
    /// </summary>
    /// <param name="contentHeight">Height of all children in pixels, gaps included.</param>
    /// <returns>Distance in pixels that the content moves up.</returns>
    public virtual int ScrollContent(int contentHeight) => 0;

    /// <summary>
    /// Continues the transitions of the picture, and updates state that depends on the final <see cref="Place"/>.
    /// Called before painting, first for the control around and then for those inside. Also called for a control out of view.
    /// </summary>
    public virtual void Animate(Ui ui)
    {
    }

    /// <summary>Sets <see cref="IsCut"/> after <see cref="Painter"/> has cut a text. A part of a control, such as the title of a tab, calls the parent instead.</summary>
    public virtual void OnTextCut() => IsCut = true;

    /// <summary>
    /// Paints the control at <see cref="Place"/>, before the controls inside.
    /// Not called for a control out of view, which can already get input in a transition. Set state for <see cref="OnInput"/> in <see cref="Animate"/>.
    /// </summary>
    public virtual void Draw(Painter painter)
    {
    }

    /// <summary>Paints what the control shows above the shadow of the menu that it has opened.</summary>
    public virtual void DrawAboveMenu(Painter painter)
    {
    }

    /// <summary>
    /// Handles keys and texts for the focused control, and the press, moves and release of a mouse button.
    /// A held control gets Escape first. Using Escape or the release prevents a click.
    /// Also called when the focus comes or goes, and for unused key presses of a focused control inside.
    /// </summary>
    /// <returns>
    /// Whether the control used a key, a text, a press or a release, which then has no other effect.
    /// For a move and the wheel, whether the view gets a result.
    /// </returns>
    public virtual bool OnInput(Ui ui, in InputEvent input) => false;

    /// <summary>
    /// Whether the last key goes on to the controls around, once the view has the result.
    /// The control gets that key again first, and must not use the key a second time.
    /// </summary>
    public bool PassesKeyOn { get; protected set; }

    /// <summary>
    /// Calls a method that a control overrides. An error goes to <see cref="Page"/>, which then shows the error.
    /// Builds, layout and painting have to call methods this way. Any other error there ends the app.
    /// </summary>
    /// <param name="method">Static callback that calls the method.</param>
    /// <param name="argument">Argument of the method.</param>
    public void Call<T>(Action<Control, T> method, T argument)
    {
        try
        {
            method(this, argument);
        }
        catch (Exception e) when (Page!.TryHandle(e))
        {
            // The window is built again without the control
        }
    }

    /// <summary>Calls a method or property with a result, as <see cref="Call{T}(Action{Control, T}, T)"/> does.</summary>
    /// <param name="method">Static callback that calls the method.</param>
    /// <param name="argument">Argument of the method.</param>
    /// <param name="otherwise">Result after an error.</param>
    public TResult Call<T, TResult>(Func<Control, T, TResult> method, T argument, TResult otherwise)
    {
        try
        {
            return method(this, argument);
        }
        catch (Exception e) when (Page!.TryHandle(e))
        {
            return otherwise;
        }
    }

    /// <summary>Calls <see cref="OnInput"/>. An error counts as an unused input.</summary>
    public bool Send(Ui ui, in InputEvent input)
        => Call(static (control, sent) => control.OnInput(sent.ui, sent.input), (ui, input), otherwise: false);

    /// <summary>Presses the control, for the mouse, Enter, Space, the keys of a menu, and automation.</summary>
    /// <param name="ui">Builder of the window.</param>
    /// <param name="isByKey">Whether a key presses the control. A menu that opens starts with the first item chosen then.</param>
    /// <returns>Whether the control can be pressed.</returns>
    public virtual bool Press(Ui ui, bool isByKey) => false;

    /// <summary>
    /// Handles the release of a mouse button on the control. The press was on the same control, or was dragged to an item of a menu.
    /// Not called for a control that <see cref="OpensPopup"/>, which is pressed without waiting for the release.
    /// </summary>
    public virtual void OnClick(Ui ui, in InputEvent input) => Press(ui, isByKey: false);

    /// <summary>Handles an action of automation that needs the state of the control, with the same result as an input.</summary>
    /// <param name="ui">Builder of the window.</param>
    /// <param name="action">Action to perform.</param>
    /// <param name="value">New value for <see cref="ControlAction.Set"/>, or null.</param>
    /// <returns>Whether the control supports the action.</returns>
    public virtual bool OnAction(Ui ui, ControlAction action, string? value) => false;

    /// <summary>Whether the control has <see cref="Total"/> rows for automation, as a list, dropdown or grid has. False after the control was removed.</summary>
    public virtual bool HasRows => false;

    /// <summary>Number of rows beside each other in each line of a grid, or 0 for any other control.</summary>
    public virtual int ItemsPerLine => 0;

    /// <summary>Describes a row for automation and screen readers. Only while <see cref="HasRows"/>.</summary>
    /// <param name="row">Index of an existing row.</param>
    public virtual RowEntry DescribeRow(int row) => throw new NotSupportedException();

    /// <summary>Handles an action of automation on a row.</summary>
    /// <param name="ui">Builder of the window.</param>
    /// <param name="action">Action to perform.</param>
    /// <param name="row">Index of an existing row.</param>
    /// <returns>Whether the row supports the action.</returns>
    public virtual bool OnRowAction(Ui ui, ControlAction action, int row) => false;

    /// <summary>Handles <see cref="ControlAction.Set"/> on a row, such as one with a check box.</summary>
    /// <param name="ui">Builder of the window.</param>
    /// <param name="row">Index of an existing row.</param>
    /// <param name="value">New value of the row, or null.</param>
    /// <returns>Whether the row can have the value.</returns>
    public virtual bool SetRow(Ui ui, int row, string? value) => false;

    /// <summary>Path and state of each item with a check box, also in folded rows. Null for a control without such items.</summary>
    public virtual List<(string Path, bool IsChecked)>? ItemStates => null;

    /// <summary>Handles <see cref="ControlAction.Set"/> on one of the <see cref="ItemStates"/>, which also changes the items below.</summary>
    /// <param name="path">Path of the item. A tree ignores the case.</param>
    /// <param name="value">New value of the item, or null.</param>
    /// <returns>Whether the item exists and can have the value.</returns>
    public virtual bool SetItem(string path, string? value) => false;

    /// <summary>Resets the result of the last input, after the build that returned the result.</summary>
    public virtual void ClearResult()
    {
    }

    public void SetPlace(Rectangle place, Rectangle contentPlace, Rectangle clip)
    {
        Place = place;
        ContentPlace = contentPlace;
        Clip = clip;
    }
}
