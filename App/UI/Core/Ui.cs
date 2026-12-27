using System.Drawing;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using ValveResourceFormat.UI.Drawing;
using ValveResourceFormat.UI.Text;

namespace ValveResourceFormat.UI.Core;

/// <summary>Builds the containers and controls of a <see cref="UiWindow"/>.</summary>
public sealed class Ui
{
    /// <summary>Scope that has not been closed yet.</summary>
    /// <param name="File">Source file that opened the scope.</param>
    /// <param name="Line">Source line that opened the scope.</param>
    /// <param name="Parent">Parent of the controls after the scope.</param>
    /// <param name="Page">Page of the controls after the scope.</param>
    /// <param name="GroupName">Group name of the controls after the scope, or null.</param>
    /// <param name="RowName">Row name of the controls after the scope, or null.</param>
    /// <param name="DisabledReason">Text that says why the controls after the scope are disabled, or null.</param>
    /// <param name="IsDisabled">Whether the controls after the scope are disabled.</param>
    /// <param name="IsHidden">Whether the controls after the scope are hidden.</param>
    /// <param name="IsInPopup">Whether the controls after the scope are in the popup.</param>
    /// <param name="IsContainer">Whether the scope has an element in the layout.</param>
    private readonly record struct OpenScope(string File, int Line, Node Parent, Page Page, string? GroupName, string? RowName, string? DisabledReason, bool IsDisabled, bool IsHidden, bool IsInPopup, bool IsContainer);

    private readonly Layout ShownLayout;
    private readonly Layout PopupLayout;

    /// <summary>Layout of the hidden controls, which is never calculated.</summary>
    private readonly Layout HiddenLayout = new();

    private readonly List<OpenScope> OpenScopes = [];
    private readonly List<Node> BuiltNodes = [];
    private readonly List<Page> BuiltPages = [];

    /// <summary>Parent of the controls that are built next.</summary>
    internal Node Parent { get; private set; } = new();

    /// <summary>Page of the controls that are built next.</summary>
    private Page CurrentPage = new();

    /// <summary>Whether the controls that are built next are disabled.</summary>
    private bool IsDisabled;

    /// <summary>Tooltip of the controls that are built next, which says why they are disabled, or null.</summary>
    private string? DisabledReason;

    /// <summary>Whether the controls that are built next are hidden.</summary>
    private bool IsHidden;

    /// <summary>Whether the controls that are built next are in the popup.</summary>
    private bool IsInPopup;

    private Layout Layout
    {
        get
        {
            if (IsHidden)
            {
                return HiddenLayout;
            }

            return IsInPopup ? PopupLayout : ShownLayout;
        }
    }

    /// <summary>Number of the current build. Unique across all windows, because a page can move to another window.</summary>
    private long Build;

    /// <summary>Limit from <see cref="NextMaxWidth"/>, or null.</summary>
    private int? MaxWidth;

    /// <summary>Whether <see cref="NextIsMain"/> was called for the next control.</summary>
    private bool IsMainNext;

    /// <summary>Look from <see cref="NextLooks"/>, or null.</summary>
    private ControlLook? FixedLook;

    /// <summary>Shortcuts that the last build asked for, and whether a held key repeats them.</summary>
    private readonly List<(Shortcut Shortcut, bool Repeats)> Shortcuts = [];

    /// <summary>Shortcut that the user pressed, or null. Set only for the build that returns the result.</summary>
    internal Shortcut? PressedShortcut { get; set; }

    /// <summary>Control that took the last input or action, or null. Set only for the build that returns the result.</summary>
    internal Control? UsedControl { get; set; }

    /// <summary>Menu that the chosen item has just closed, or null. Set only for the build that returns the result.</summary>
    internal ShownMenu? ChosenMenu { get; set; }

    /// <summary>Time of the frame, for delays and animations. Only the difference between two times is meaningful.</summary>
    public TimeSpan Time { get; internal set; }

    /// <summary>Title for the controls that are built next until the current scope closes, or null.</summary>
    internal string? GroupName { get; set; }

    /// <summary>Visible name of the controls that are built next until the current scope closes, or null. Set by a named row.</summary>
    internal string? RowName { get; set; }

    internal Fonts Fonts { get; }

    internal Focus Focus { get; }

    internal Layers Layers { get; }

    internal Scale Scale { get; private set; }

    /// <inheritdoc cref="UiWindow.InputSettings"/>
    internal InputSettings InputSettings { get; set; }

    internal bool IsWindowActive { get; set; } = true;

    /// <summary>Pointer position in pixels of the window, or null while the pointer is elsewhere.</summary>
    internal Point? Pointer { get; set; }

    /// <summary>Last text passed to <see cref="Copy"/>, or null.</summary>
    internal string? CopiedText { get; set; }

    /// <summary>Whether the clipboard has a text to paste.</summary>
    internal bool CanPaste { get; set; }

    /// <summary>Whether <see cref="Paste"/> was called.</summary>
    internal bool HasRequestedPaste { get; set; }

    /// <summary>Control that gets the next pasted text, or null for the one with the focus.</summary>
    internal Control? PasteTarget { get; set; }

    /// <summary>Whether <see cref="EndComposition"/> was called.</summary>
    internal bool HasEndedComposition { get; set; }

    /// <summary>Control to scroll to after the next layout, and whether in a transition. Null for none.</summary>
    private (Control Control, bool IsSmooth)? ScrollTarget;

    /// <summary>Earliest time passed to <see cref="WakeAt"/> in the last build, or null.</summary>
    internal TimeSpan? WakeTime { get; private set; }

    /// <summary>All controls, items and page roots of the last build, in build order. The first one is the page of the window.</summary>
    internal ReadOnlySpan<Node> Nodes => CollectionsMarshal.AsSpan(BuiltNodes);

    /// <summary>All pages of the last build, in build order.</summary>
    internal ReadOnlySpan<Page> Pages => CollectionsMarshal.AsSpan(BuiltPages);

    /// <param name="layout">Layout of the content.</param>
    /// <param name="popupLayout">Layout of the open popup.</param>
    /// <param name="fonts">Fonts of all windows.</param>
    internal Ui(Layout layout, Layout popupLayout, Fonts fonts)
    {
        ShownLayout = layout;
        PopupLayout = popupLayout;
        Fonts = fonts;
        Focus = new Focus(this);
        Layers = new Layers(Focus);
    }

    /// <summary>Builds a page as the content of the window.</summary>
    internal void Run(Page page, Scale scale, TimeSpan time, long build)
    {
        Build = build;
        Scale = scale;
        Time = time;
        WakeTime = null;
        MaxWidth = null;
        IsMainNext = false;
        FixedLook = null;
        IsDisabled = false;
        DisabledReason = null;
        IsHidden = false;
        IsInPopup = false;
        GroupName = null;
        RowName = null;
        ShownLayout.Begin(scale);
        PopupLayout.Begin(scale);
        HiddenLayout.Begin(scale);
        OpenScopes.Clear();
        BuiltNodes.Clear();
        BuiltPages.Clear();
        Shortcuts.Clear();
        EnterPage(page);
        RunPage(page);
    }

    /// <summary>Calls the callback of the current page, and checks that all scopes were closed. An error that the page handles closes the open scopes.</summary>
    private void RunPage(Page page)
    {
        var depth = OpenScopes.Count;
        page.HasFailed = false;

        try
        {
            page.Build?.Invoke(this);
            ThrowIfOpen(depth);
        }
        catch (Exception e) when (page.TryHandle(e))
        {
            while (OpenScopes.Count > depth)
            {
                Close(OpenScopes.Count);
            }

            MaxWidth = null;
            IsMainNext = false;
            FixedLook = null;
        }
    }

    /// <summary>Removes the items that the build left out. Only for shown builds, because a view may return early after an input.</summary>
    internal void RemoveOldItems()
    {
        foreach (var node in BuiltNodes)
        {
            node.RemoveOldItems(Build);
        }
    }

    /// <summary>Whether the last build contained a node.</summary>
    internal bool IsBuilt(Node node) => node.LastBuild == Build;

    /// <summary>Whether the last build contained a control, and neither disabled nor hid the control.</summary>
    internal bool CanTakeInput(Control control) => control.IsEnabled && !control.IsHidden && IsBuilt(control);

    /// <summary>Arranges the content from left to right.</summary>
    /// <param name="wraps">Whether content that doesn't fit wraps to the next line. The lines are only as high as the content, without free height to grow into.</param>
    /// <param name="hasSpacing">Whether the content is a line of controls, with space between them and centered vertically.</param>
    public Scope Row(bool wraps = false, bool hasSpacing = false, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var style = new LayoutStyle { Arrangement = wraps ? Arrangement.WrappingRow : Arrangement.Row };

        if (hasSpacing)
        {
            style = style with { Gap = Theme.Spacing, AlignY = Alignment.Center };
        }

        return OpenContainer(style, file, line);
    }

    /// <summary>Arranges the content from top to bottom.</summary>
    /// <param name="hasSpacing">Whether there is space around and between the content.</param>
    public Scope Column(bool hasSpacing = false, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var spacing = hasSpacing ? Theme.Spacing : 0;
        return OpenContainer(new LayoutStyle { Arrangement = Arrangement.Column, Padding = new Edges(spacing), Gap = spacing }, file, line);
    }

    /// <summary>Arranges rows from top to bottom, with the names of all rows in one column.</summary>
    public Scope Form([CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
        => OpenContainer(new LayoutStyle { Arrangement = Arrangement.Form, Gap = Theme.Spacing }, file, line);

    /// <summary>
    /// Shares the free space with other areas and arranges the content from top to bottom.
    /// The content doesn't change the size of the area, and is clipped where it doesn't fit.
    /// </summary>
    public Scope Area([CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
        => OpenContainer(new LayoutStyle { Width = Sizing.Grow, Height = Sizing.Grow, IgnoresContent = true }, file, line);

    /// <summary>Adds flexible space, which moves the following content to the end of a row.</summary>
    public void Space([CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        Layout.Add(new LayoutStyle { Width = Sizing.Grow });
#if DEBUG
        Layout.SetSource(file, line);
#endif
    }

    /// <summary>Limits the width of the next control or container, in pixels at 100% scale.</summary>
    public void NextMaxWidth(int width) => MaxWidth = width;

    /// <summary>Makes the next control the main one of its page, for <see cref="Page.FocusMain"/>.</summary>
    public void NextIsMain() => IsMainNext = true;

    /// <summary>Draws the next control with a fixed look, to compare all looks side by side. The control still takes input.</summary>
    public void NextLooks(ControlLook look) => FixedLook = look;

    /// <summary>Disables all controls inside, which stay visible but take no input.</summary>
    /// <param name="isDisabled">Whether to disable the controls. False changes nothing, also inside of a disabled scope.</param>
    /// <param name="reason">Tooltip of the disabled controls that says why, or null to keep the usual tooltips.</param>
    public Scope Disable(bool isDisabled, string? reason = null, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var scope = Open(file, line, isContainer: false);

        if (isDisabled)
        {
            IsDisabled = true;
            DisabledReason = reason ?? DisabledReason;
        }

        return scope;
    }

    /// <summary>Hides all controls inside, but automation still lists them. Use a plain <c>if</c> for controls that automation does not need.</summary>
    /// <param name="isHidden">Whether to hide the controls. False changes nothing, also inside of a hidden scope.</param>
    public Scope Hide(bool isHidden, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var scope = Open(file, line, isContainer: false);
        IsHidden |= isHidden;
        return scope;
    }

    /// <summary>
    /// Identifies the controls inside by an object, which is required for controls that are built in a loop.
    /// The state of the controls is lost once a build leaves the object out.
    /// </summary>
    /// <param name="item">Object that is compared by reference, or a string that is unique among the siblings.</param>
    public Scope Item<T>(T item, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0) where T : class
    {
        var node = GetNode<ItemNode>(file, line, item);
        var scope = Open(file, line, isContainer: false);
        Parent = node;
        return scope;
    }

    /// <summary>Builds the controls of a page.</summary>
    /// <param name="page">Page that keeps the state of the controls.</param>
    public Scope Page(Page page, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var scope = Open(file, line, isContainer: false);
        page.Root.Parent = Parent;
        EnterPage(page);
        return scope;
    }

    /// <summary>
    /// Builds a page with the callback of the page, which also gets the errors.
    /// The page fills an <see cref="Area"/>, so the content never moves anything around the page.
    /// </summary>
    public void BuildPage(Page page, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        using (Page(page, file, line))
        using (Area(file, line))
        {
            RunPage(page);
        }
    }

    /// <summary>Whether a control of the page, or of a page inside, took the input or action that this build returns.</summary>
    public bool IsUsed(Page page)
    {
        for (Node? node = UsedControl; node != null; node = node.Parent)
        {
            if (node == page.Root)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Asks for a key, wherever the focus is. The control with the focus gets the key first.
    /// Each shortcut belongs to one place in the window.
    /// </summary>
    /// <param name="shortcut">Key with exactly these modifiers.</param>
    /// <param name="repeats">Whether a held key counts again and again, for a shortcut that goes in steps.</param>
    /// <returns>Whether the user pressed the key.</returns>
    public bool Shortcut(Shortcut shortcut, bool repeats = false)
    {
        Shortcuts.Add((shortcut, repeats));
        return shortcut == PressedShortcut;
    }

    /// <summary>Sets <see cref="PressedShortcut"/> when the last build asked for the key.</summary>
    /// <returns>Whether the key belongs to a shortcut, and must have no other effect.</returns>
    internal bool PressShortcut(in InputEvent input)
    {
        var pressed = new Shortcut(
            input.Key,
            Ctrl: (input.Modifiers & KeyModifiers.Ctrl) != 0,
            Shift: (input.Modifiers & KeyModifiers.Shift) != 0,
            Alt: (input.Modifiers & KeyModifiers.Alt) != 0);

        foreach (var (shortcut, repeats) in Shortcuts)
        {
            if (shortcut != pressed)
            {
                continue;
            }

            if (repeats || !input.IsRepeat)
            {
                PressedShortcut = pressed;
            }

            return true;
        }

        return false;
    }

    /// <summary>Requests a frame at the given time, even when nothing else happens until then.</summary>
    public void WakeAt(TimeSpan time)
    {
        if (WakeTime == null || time < WakeTime)
        {
            WakeTime = time;
        }
    }

    /// <summary>Scrolls all areas around a control after the next layout, so that the control shows.</summary>
    /// <param name="control">Control to show.</param>
    /// <param name="isSmooth">Whether to scroll in a transition. False for steps that a held key repeats.</param>
    internal void ScrollIntoView(Control control, bool isSmooth) => ScrollTarget = (control, isSmooth);

    /// <summary>Scrolls to the control of the last <see cref="ScrollIntoView"/>. Call after the layout.</summary>
    /// <returns>Whether the layout has to be calculated again.</returns>
    internal bool ScrollToTarget()
    {
        if (ScrollTarget is not { } target)
        {
            return false;
        }

        ScrollTarget = null;

        if (!IsBuilt(target.Control) || target.Control.IsHidden)
        {
            return false;
        }

        var place = target.Control.Place;
        var hasScrolled = false;

        for (var area = FindArea(target.Control); area != null; area = FindArea(area))
        {
            var position = area.ScrollPosition;
            place = area.ScrollIntoView(place, target.IsSmooth);
            hasScrolled |= area.ScrollPosition != position;
        }

        if (hasScrolled && target.IsSmooth && InputSettings.RunsTransitions)
        {
            // The transition moves from the next frame on
            WakeAt(Time);
        }

        return hasScrolled;
    }

    /// <summary>Finds the innermost area that scrolls a control, or null. The control that opened a popup doesn't scroll the popup.</summary>
    internal static ScrollArea? FindArea(Control control)
    {
        for (var node = control.Parent; node != null; node = node.Parent)
        {
            if (node is ScrollArea area && area.IsInPopup == control.IsInPopup)
            {
                return area;
            }
        }

        return null;
    }

    /// <summary>Copies a text to the clipboard after the frame.</summary>
    internal void Copy(string text) => CopiedText = text;

    /// <summary>Reads the clipboard after the frame, and passes the text to a control as an input.</summary>
    internal void Paste(Control target)
    {
        PasteTarget = target;
        HasRequestedPaste = true;
    }

    /// <summary>Cancels the composition of the input method, after the control has inserted or dropped the incomplete text.</summary>
    internal void EndComposition() => HasEndedComposition = true;

    /// <summary>Adds a control to the current container, with the state from the last build.</summary>
    /// <param name="role">Kind of the control.</param>
    /// <param name="name">Name for automation.</param>
    /// <param name="file">Source file of the view that builds the control.</param>
    /// <param name="line">Line of the view that builds the control.</param>
    /// <param name="style">Layout options of the control.</param>
    internal T Add<T>(Role role, string name, string file, int line, in LayoutStyle style = default) where T : Control, new()
    {
        var control = GetNode<T>(file, line, item: null);

        control.Page = CurrentPage;
        control.Role = role;
        control.Name = name;
        control.IsEnabled = !IsDisabled;

        // Not for labels, or for the icon and text of a button, which would take the tooltip from the button
        control.DisabledReason = control.IsInteractive ? DisabledReason : null;

        control.IsHidden = IsHidden;
        control.IsInPopup = IsInPopup;
        control.GroupName = GroupName;
        control.RowName = RowName;
        control.FixedLook = FixedLook;
        control.Element = AddElement(style, control);
        FixedLook = null;

        if (IsMainNext)
        {
            CurrentPage.Main = control;
            IsMainNext = false;
        }

        return control;
    }

    /// <summary>Makes a control that was just added the current container.</summary>
    internal Scope Enter(Control control, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var scope = Open(file, line, isContainer: true);
        Layout.Enter(control.Element);
        Parent = control;
        return scope;
    }

    /// <summary>Makes a control the parent of the next controls, which are not laid out inside of it.</summary>
    internal Scope EnterParent(Control control, string file, int line)
    {
        var scope = Open(file, line, isContainer: false);
        Parent = control;
        return scope;
    }

    /// <summary>
    /// Gets the menu that a control has opened, or null.
    /// The control builds the menu then, also when the build returns the item that has just closed the menu.
    /// </summary>
    internal ShownMenu? GetMenu(Control opener)
    {
        var menu = Layers.Menu ?? ChosenMenu;
        return menu?.Opener == opener ? menu : null;
    }

    /// <summary>Adds the popup of a control as the current container. The popup is laid out in the window, and has the name of the opener.</summary>
    /// <param name="opener">Control that opened the popup.</param>
    /// <param name="role">Kind of the popup.</param>
    /// <param name="style">Layout options of the popup.</param>
    /// <param name="file">Source file of the view that builds the popup.</param>
    /// <param name="line">Line of the view that builds the popup.</param>
    internal Scope OpenPopup<T>(Control opener, Role role, LayoutStyle style, string file, int line) where T : Control, new()
    {
        var scope = Open(file, line, isContainer: true);
        IsInPopup = true;
        Parent = opener;

        var popup = Add<T>(role, opener.Name, file, line, style);
        Layout.Enter(popup.Element);
        Parent = popup;
        GroupName = null;
        RowName = null;
        return scope;
    }

    /// <summary>Adds a container with any layout, for containers that belong to a control.</summary>
    internal Scope OpenContainer(LayoutStyle style, string file, int line)
    {
        Layout.Enter(AddElement(style));
#if DEBUG
        Layout.SetSource(file, line);
#endif
        return Open(file, line, isContainer: true);
    }

    /// <summary>Adds an element with the limit from <see cref="NextMaxWidth"/>.</summary>
    private int AddElement(LayoutStyle style, Control? control = null)
    {
        if (MaxWidth != null)
        {
            style = style with { Width = style.Width with { Largest = MaxWidth } };
            MaxWidth = null;
        }

        return Layout.Add(style, control);
    }

    private Scope Open(string file, int line, bool isContainer)
    {
        OpenScopes.Add(new OpenScope(file, line, Parent, CurrentPage, GroupName, RowName, DisabledReason, IsDisabled, IsHidden, IsInPopup, isContainer));
        return new Scope(this, OpenScopes.Count);
    }

    /// <summary>Closes the innermost scope.</summary>
    /// <param name="depth">Expected number of open scopes.</param>
    internal void Close(int depth)
    {
        ThrowIfOpen(depth);

        var scope = OpenScopes[^1];
        OpenScopes.RemoveAt(OpenScopes.Count - 1);

        if (scope.IsContainer)
        {
            // Before the state changes, which selects the layout
            Layout.Leave();
        }

        Parent = scope.Parent;
        CurrentPage = scope.Page;
        GroupName = scope.GroupName;
        RowName = scope.RowName;
        DisabledReason = scope.DisabledReason;
        IsDisabled = scope.IsDisabled;
        IsHidden = scope.IsHidden;
        IsInPopup = scope.IsInPopup;
    }

    private void ThrowIfOpen(int depth)
    {
        if (OpenScopes.Count > depth)
        {
            var scope = OpenScopes[^1];
            throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, $"The scope of {scope.File}:{scope.Line} was not closed. Put a \"using\" with braces around what belongs into it."));
        }
    }

    private T GetNode<T>(string file, int line, object? item) where T : Node, new()
    {
        var node = Parent.GetChild<T>(file, line, item, Build);
        BuiltNodes.Add(node);
        return node;
    }

    private void EnterPage(Page page)
    {
        // Page roots have no parent that counts the builds
        page.Root.LastBuild = Build;

        BuiltNodes.Add(page.Root);
        BuiltPages.Add(page);
        Parent = page.Root;
        CurrentPage = page;
    }
}
