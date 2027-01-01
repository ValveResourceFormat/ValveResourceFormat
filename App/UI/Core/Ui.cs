using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Drawing;
using ValveResourceFormat.UI.Text;

namespace ValveResourceFormat.UI.Core;

/// <summary>Builds the containers and controls of a <see cref="UiWindow"/>.</summary>
public sealed class Ui
{
    /// <summary>Parent, page, names and state of the controls that are built next, until the current scope closes.</summary>
    private struct Context
    {
        public Node Parent { get; set; }

        public Page Page { get; set; }

        /// <summary>Title of the group around the controls, or null.</summary>
        public string? GroupName { get; set; }

        /// <summary>Visible name of the row or column around the controls, or null.</summary>
        public string? RowName { get; set; }

        public bool FillsWidth { get; set; }

        public bool IsInToolbar { get; set; }

        /// <summary>Tooltip that says why the controls are disabled, or null.</summary>
        public string? DisabledReason { get; set; }

        public bool IsDisabled { get; set; }

        public bool IsHidden { get; set; }

        /// <inheritdoc cref="Control.IsBlocked"/>
        public bool IsBlocked { get; set; }

        /// <inheritdoc cref="Control.IsBehind"/>
        public bool IsBehind { get; set; }

        /// <inheritdoc cref="Control.IsInFold"/>
        public bool IsInFold { get; set; }

        /// <summary>Dialog around the controls, or null.</summary>
        public Dialog? Dialog { get; set; }

        public bool IsInPopup { get; set; }
    }

    /// <summary>Scope that has not been closed yet.</summary>
    /// <param name="File">Source file that opened the scope.</param>
    /// <param name="Line">Source line that opened the scope.</param>
    /// <param name="Outer">Context of the controls after the scope.</param>
    /// <param name="IsContainer">Whether the scope has an element in the layout.</param>
    private readonly record struct OpenScope(string File, int Line, Context Outer, bool IsContainer);

    private readonly Layout ShownLayout;
    private readonly Layout PopupLayout;

    /// <summary>Layout of the hidden controls, which is never calculated.</summary>
    private readonly Layout HiddenLayout = new();

    private readonly List<OpenScope> OpenScopes = [];
    private readonly List<Node> BuiltNodes = [];
    private readonly List<Page> BuiltPages = [];

    private Context Current;

    /// <summary>Parent of the controls that are built next.</summary>
    internal Node Parent
    {
        get => Current.Parent;
        private set => Current.Parent = value;
    }

    private Layout Layout
    {
        get
        {
            if (Current.IsHidden)
            {
                return HiddenLayout;
            }

            return Current.IsInPopup ? PopupLayout : Current.Dialog?.Layout ?? ShownLayout;
        }
    }

    /// <summary>Number of the current build. Unique across all windows, because a page can move to another window.</summary>
    private long Build;

    /// <summary>Limit from <see cref="NextMaxWidth"/>, or null.</summary>
    private int? MaxWidth;

    /// <summary>Turn from <see cref="NextHideOrder"/>, or 0 for none.</summary>
    private int HideOrder;

    /// <summary>Whether <see cref="NextIsMain"/> was called and no control has followed yet.</summary>
    private bool IsMainNext;

    /// <summary>Look from <see cref="NextLooks"/>, or null.</summary>
    private ControlLook? FixedLook;

    /// <summary>Shortcuts of the last build with their pages. Repeats: a held key counts again. IsDisabled: the scope was disabled.</summary>
    private readonly List<(Shortcut Shortcut, Page Page, bool Repeats, bool IsDisabled)> Shortcuts = [];

    /// <summary>Shortcut that the user pressed and the page that gets it, or null. Set only for the build that returns the result.</summary>
    internal (Shortcut Shortcut, Page Page)? PressedShortcut { get; set; }

    /// <summary>Menu that the chosen item has just closed, or null. Set only for the build that returns the result.</summary>
    internal ShownMenu? ChosenMenu { get; set; }

    /// <summary>Time of the frame, for delays and animations. Only the difference between two times is meaningful.</summary>
    public TimeSpan Time { get; internal set; }

    /// <summary>Whether the current or last build is painted, and not only for an input.</summary>
    internal bool IsPainted { get; private set; }

    /// <summary>Title for the controls that are built next until the current scope closes, or null.</summary>
    internal string? GroupName
    {
        get => Current.GroupName;
        set => Current.GroupName = value;
    }

    /// <summary>Visible name of the controls that are built next until the current scope closes, or null. Set by a named row or column.</summary>
    internal string? RowName
    {
        get => Current.RowName;
        set => Current.RowName = value;
    }

    /// <summary>Whether the next buttons and check boxes in a column take the whole width, until the current scope closes. Set by a sidebar and a row of settings.</summary>
    internal bool FillsWidth
    {
        get => Current.FillsWidth;
        set => Current.FillsWidth = value;
    }

    /// <summary>Value of <see cref="Control.IsInToolbar"/> for the next controls, until the current scope closes.</summary>
    internal bool IsInToolbar
    {
        get => Current.IsInToolbar;
        set => Current.IsInToolbar = value;
    }

    /// <summary>Height in pixels that the last toolbar covers at the upper edge of its picture, by the last layout.</summary>
    public int ToolbarHeight { get; internal set; }

    /// <summary>Size in pixels of a field with a text of the normal size, without the padding.</summary>
    internal Size FieldSize
    {
        get
        {
            var fontSize = Scale.ToFontPixels(TextSize.Normal);
            return new Size(Theme.FieldWidth * fontSize, Fonts.GetLineHeight(fontSize));
        }
    }

    /// <summary>Width of the next button or check box, which only <see cref="FillsWidth"/> makes wider than the content.</summary>
    internal Sizing WidthOfButton => FillsWidth && !Layout.IsInRow ? Sizing.Grow : default;

    internal Fonts Fonts { get; }

    internal Focus Focus { get; }

    internal Layers Layers { get; }

    /// <summary>Scale of the window, which only a painted build changes.</summary>
    internal Scale Scale { get; set; }

    /// <inheritdoc cref="UiWindow.InputSettings"/>
    internal InputSettings InputSettings { get; set; }

    /// <inheritdoc cref="UiWindow.IsActive"/>
    internal bool IsWindowActive { get; set; } = true;

    /// <summary>Pointer position in pixels of the window, or null while the pointer is elsewhere.</summary>
    internal Point? Pointer { get; set; }

    /// <summary>Last text passed to <see cref="Copy"/>, or null.</summary>
    internal string? CopiedText { get; set; }

    /// <summary>Number of texts copied so far, which tells a job whether another one has followed.</summary>
    private int CopyCount;

    /// <summary>Whether the clipboard has a text to paste.</summary>
    internal bool CanPaste { get; set; }

    /// <summary>Inputs from <see cref="Paste"/> that still need the text of the clipboard.</summary>
    internal Queue<InputEvent> RequestedPastes { get; } = [];

    /// <summary>Whether <see cref="EndComposition"/> was called.</summary>
    internal bool HasEndedComposition { get; set; }

    /// <summary>Control to scroll to after the next layout, whether in a transition, and whether to the top of the area. Null for none.</summary>
    private (Control Control, bool IsSmooth, bool IsAtTop)? ScrollTarget;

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

    /// <summary>Builds a page as the content of the window, with the current <see cref="Time"/> and <see cref="Scale"/>.</summary>
    /// <param name="page">Page to build.</param>
    /// <param name="build">Number of the build.</param>
    /// <param name="isPainted">Value of <see cref="IsPainted"/>.</param>
    /// <param name="dialog">Closed dialog that contained the page, for its last build, or null.</param>
    internal void Run(Page page, long build, bool isPainted, Dialog? dialog = null)
    {
        Build = build;
        IsPainted = isPainted;
        WakeTime = null;
        MaxWidth = null;
        HideOrder = 0;
        IsMainNext = false;
        FixedLook = null;
        Current = new Context { Dialog = dialog };
        ShownLayout.Begin(Scale);
        PopupLayout.Begin(Scale);
        HiddenLayout.Begin(Scale);
        dialog?.Layout.Begin(Scale);
        OpenScopes.Clear();

        foreach (var node in BuiltNodes)
        {
            (node as Control)?.Call(static (control, _) => control.BeforeBuild(), this);
        }

        BuiltNodes.Clear();
        BuiltPages.Clear();
        Shortcuts.Clear();
        EnterPage(page);
        RunPage(page);
    }

    /// <summary>Calls the callback of the current page, and checks that all scopes were closed. An error that the page handles closes the open scopes.</summary>
    internal void RunPage(Page page)
    {
        var depth = OpenScopes.Count;
        page.HasFailed = false;

        try
        {
            page.Build?.Invoke(this);
            ThrowIfOpen(depth);
            ThrowIfMenuIsMissing(page);
        }
        catch (Exception e) when (page.TryHandle(e))
        {
            while (OpenScopes.Count > depth)
            {
                Close(OpenScopes.Count);
            }
        }

        // None of them reaches the controls behind the page
        MaxWidth = null;
        HideOrder = 0;
        IsMainNext = false;
        FixedLook = null;
    }

    /// <summary>
    /// Throws when a list or tab bar of the page has an open menu that the view has not built. The menu would be invisible, and take the next click.
    /// Only for shown builds, because a view may return early after an input. Debug builds only.
    /// </summary>
    [Conditional("DEBUG")]
    private void ThrowIfMenuIsMissing(Page page)
    {
        // Other controls have no target, and build their menus themselves
        if (!IsPainted || Layers.Menu is not { Target: not null, IsTargetGone: false } menu)
        {
            return;
        }

        var isOpenedHere = menu.Opener.Page == page && IsBuilt(menu.Opener);

        if (isOpenedHere && Find(Role.Menu) == null)
        {
            throw new InvalidOperationException($"The menu of \"{menu.Opener.Name}\" is open, but was not built. Call ui.ContextMenu while the control returns a menu.");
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

    /// <summary>Returns a control that the last build contained, and null for any other one.</summary>
    internal Control? KeepBuilt(Control? control) => control != null && IsBuilt(control) ? control : null;

    /// <summary>Finds the first control of a kind in the last build, or null.</summary>
    internal Control? Find(Role role)
    {
        foreach (var node in BuiltNodes)
        {
            if (node is Control control && control.Role == role)
            {
                return control;
            }
        }

        return null;
    }

    /// <summary>Whether the last build contained a control, and neither disabled, blocked, hid nor folded the control. False behind a dialog.</summary>
    internal bool CanTakeInput(Control control)
    {
        if (!IsBuilt(control) || Layers.IsOutOfReach(control))
        {
            return false;
        }

        return control.IsEnabled && !control.IsHidden && !control.IsInFold && !control.IsPictureOnly;
    }

    /// <summary>Arranges the content from left to right.</summary>
    /// <param name="wraps">Whether content that doesn't fit wraps to the next line. The lines are only as high as the content, without free height to grow into.</param>
    /// <param name="hasSpacing">Whether the content is a line of controls, with space between them and centered vertically.</param>
    /// <param name="isTopAligned">Whether content with <paramref name="hasSpacing"/> begins at the top instead, such as groups of different heights.</param>
    /// <param name="hasLargeSpacing">Whether the content is a line of groups of controls, with more space between them than inside. Wrapped lines have the usual space.</param>
    public Scope Row(bool wraps = false, bool hasSpacing = false, bool isTopAligned = false, bool hasLargeSpacing = false, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var style = new LayoutStyle { Arrangement = wraps ? Arrangement.WrappingRow : Arrangement.Row };

        if (hasSpacing || hasLargeSpacing)
        {
            style = style with { Gap = Theme.Spacing, AlignY = isTopAligned ? Alignment.Start : Alignment.Center };
        }

        if (hasLargeSpacing)
        {
            style = style with { Gap = Theme.LargeSpacing, LineGap = Theme.Spacing };
        }

        return OpenContainer(style, file, line);
    }

    /// <summary>Arranges controls without a field, such as a check box, in a row as high as one with a field.</summary>
    public Scope FieldRow([CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
        => OpenContainer(new LayoutStyle
        {
            Arrangement = Arrangement.Row,
            Padding = Theme.FramePadding with { Left = 0, Right = 0 },
            Gap = Theme.Spacing,
            AlignY = Alignment.Center,
        }, file, line);

    /// <summary>Arranges the content from top to bottom.</summary>
    /// <param name="hasSpacing">Whether there is space around and between the content.</param>
    /// <param name="hasLargeSpacing">Whether that space is larger, for the parts of a page.</param>
    public Scope Column(bool hasSpacing = false, bool hasLargeSpacing = false, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var spacing = hasSpacing ? Theme.Spacing : 0;

        if (hasLargeSpacing)
        {
            spacing = Theme.LargeSpacing;
        }

        return OpenContainer(new LayoutStyle { Arrangement = Arrangement.Column, Padding = new Edges(spacing), Gap = spacing }, file, line);
    }

    /// <summary>Arranges rows from top to bottom, with the names of all rows in one column.</summary>
    public Scope Form([CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
        => OpenContainer(new LayoutStyle { Arrangement = Arrangement.Form, Gap = Theme.Spacing }, file, line);

    /// <summary>
    /// Shares the free space with other areas and arranges the content from top to bottom.
    /// The content doesn't change the size of the area, and is clipped where it doesn't fit.
    /// </summary>
    /// <param name="smallestHeight">Height in pixels at 100% scale that a scroll area above or below leaves to the area.</param>
    public Scope Area(int smallestHeight = 0, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
        => OpenContainer(new LayoutStyle { Width = Sizing.Grow, Height = new Sizing(Grows: true, smallestHeight), IgnoresContent = true }, file, line);

    /// <summary>Shares the free space with other areas, and puts the parts over each other, with the last one in front.</summary>
    public Scope Stack([CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
        => OpenContainer(new LayoutStyle { Arrangement = Arrangement.Stack, Width = Sizing.Grow, Height = Sizing.Grow, IgnoresContent = true }, file, line);

    /// <summary>Adds flexible space, which moves the following content to the end of a row or column.</summary>
    public void Space([CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        Layout.AddSpace();
#if DEBUG
        Layout.SetSource(file, line);
#endif
    }

    /// <summary>Limits the width of the next control or container, in pixels at 100% scale.</summary>
    public void NextMaxWidth(int width) => MaxWidth = width;

    /// <summary>Hides the next control or container when the row around is too narrow for everything. Not in a row that wraps.</summary>
    /// <param name="order">Turn in which the row hides the control, from 1 on.</param>
    public void NextHideOrder(int order) => HideOrder = order;

    /// <summary>Makes the next page or interactive control the main one of its page, for <see cref="Page.FocusMain"/>. Not the label of a row in front.</summary>
    public void NextIsMain() => IsMainNext = true;

    /// <summary>Draws the next interactive control with a fixed look, to compare all looks side by side. The control still takes input.</summary>
    public void NextLooks(ControlLook look) => FixedLook = look;

    /// <summary>Disables all controls inside, which stay visible but take no input.</summary>
    /// <param name="isDisabled">Whether to disable the controls. False changes nothing, also inside of a disabled scope.</param>
    /// <param name="reason">Tooltip of the disabled controls that says why, or null to keep the usual tooltips.</param>
    public Scope Disable(bool isDisabled, string? reason = null, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var scope = Open(file, line, isContainer: false);

        if (isDisabled)
        {
            Current.IsDisabled = true;
            Current.DisabledReason = reason ?? Current.DisabledReason;
        }

        return scope;
    }

    /// <summary>Hides all controls inside, but automation still lists them. Use a plain <c>if</c> for controls that automation does not need.</summary>
    /// <param name="isHidden">Whether to hide the controls. False changes nothing, also inside of a hidden scope.</param>
    public Scope Hide(bool isHidden, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var scope = Open(file, line, isContainer: false);
        Current.IsHidden |= isHidden;
        return scope;
    }

    /// <summary>
    /// Keeps the mouse and keyboard from all controls inside, which look as before, while work that shows above goes on.
    /// A focused control inside gets the focus back after that, unless the user has moved the focus elsewhere.
    /// </summary>
    /// <param name="isBlocked">Whether to block the controls. False changes nothing, also inside of a blocked scope.</param>
    public Scope Block(bool isBlocked, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var scope = Open(file, line, isContainer: false);
        Current.IsBlocked |= isBlocked;
        return scope;
    }

    /// <summary>
    /// Places the controls inside without painting, so that a viewer draws the first picture behind the old content.
    /// The controls take no input, and automation doesn't list any.
    /// </summary>
    public Scope Behind([CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var scope = Block(true, file, line);
        Current.IsBehind = true;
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

        if (IsMainNext)
        {
            Current.Page.Main = page.Root;
            IsMainNext = false;
        }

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
        using (Area(file: file, line: line))
        {
            RunPage(page);
        }
    }

    /// <summary>
    /// Asks for a key. The control with the focus gets the key first.
    /// In a disabled scope the key does nothing. Hidden, blocked or behind a dialog, the shortcut doesn't count.
    /// </summary>
    /// <param name="shortcut">Key with exactly these modifiers.</param>
    /// <param name="repeats">Whether a held key counts again and again, for a shortcut that goes in steps.</param>
    /// <returns>Whether the user pressed the key.</returns>
    public bool Shortcut(Shortcut shortcut, bool repeats = false)
    {
        if (Current.IsHidden || Current.IsBlocked || Layers.IsOutOfReach(Current.Dialog))
        {
            return false;
        }

        Shortcuts.Add((shortcut, Current.Page, repeats, Current.IsDisabled));
        return !Current.IsDisabled && PressedShortcut == (shortcut, Current.Page);
    }

    /// <summary>Whether a page, or a page inside, has asked for a key in the current build so far.</summary>
    public bool HasShortcut(Page page, Shortcut shortcut)
    {
        foreach (var asked in Shortcuts)
        {
            if (asked.Shortcut == shortcut && Focus.IsInside(asked.Page.Root, page.Root))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Sets <see cref="PressedShortcut"/> when the last build asked for the key, unless in a disabled scope.</summary>
    /// <returns>Whether the key belongs to a shortcut, and must have no other effect.</returns>
    internal bool PressShortcut(in InputEvent input)
    {
        var pressed = new Shortcut(
            input.Key,
            Ctrl: (input.Modifiers & KeyModifiers.Ctrl) != 0,
            Shift: (input.Modifiers & KeyModifiers.Shift) != 0,
            Alt: (input.Modifiers & KeyModifiers.Alt) != 0);

        if (PressShortcutAround(Focus.ContentStart, pressed, input.IsRepeat))
        {
            return true;
        }

        // A plain key would surprise the user of another page
        if (pressed.Ctrl && PressShortcut(pressed, input.IsRepeat, root: null))
        {
            return true;
        }

        return PressShortcut(pressed, input.IsRepeat, Pages[0].Root);
    }

    /// <summary>Presses a shortcut in the closest page around a node that has asked for the key. Leaves out the page of the window.</summary>
    /// <inheritdoc cref="PressShortcut(Shortcut, bool, Node?)"/>
    internal bool PressShortcutAround(Node? node, Shortcut pressed, bool isRepeat)
    {
        while (node != null && node != Pages[0].Root)
        {
            if (PressShortcut(pressed, isRepeat, node))
            {
                return true;
            }

            node = node.Parent;
        }

        return false;
    }

    /// <summary>Presses the first matching shortcut of a page.</summary>
    /// <param name="pressed">Pressed key.</param>
    /// <param name="isRepeat">Whether the key is held.</param>
    /// <param name="root">Root of the page, or null for all pages but the one of the window.</param>
    /// <returns>Whether the page has asked for the key.</returns>
    private bool PressShortcut(Shortcut pressed, bool isRepeat, Node? root)
    {
        foreach (var (shortcut, page, repeats, isDisabled) in Shortcuts)
        {
            var isAsked = root == null ? page != Pages[0] : page.Root == root;

            if (shortcut != pressed || !isAsked)
            {
                continue;
            }

            if (!isDisabled && (repeats || !isRepeat))
            {
                PressedShortcut = (pressed, page);
            }

            return true;
        }

        return false;
    }

    /// <summary>Converts a size at 100% scale to pixels of the window, for an <see cref="Image"/>.</summary>
    public int ToPixels(int size) => Scale.ToPixels(size);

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
    /// <param name="isSmooth">Whether to scroll in a motion. False for steps that a held key repeats.</param>
    internal void ScrollIntoView(Control control, bool isSmooth) => ScrollTarget = (control, isSmooth, IsAtTop: false);

    /// <summary>Scrolls a control to the top of the areas around after the next layout, as far as the content goes.</summary>
    /// <param name="control">Control to show.</param>
    /// <param name="isSmooth">Whether to scroll in a motion.</param>
    internal void ScrollToTop(Control control, bool isSmooth) => ScrollTarget = (control, isSmooth, IsAtTop: true);

    /// <summary>Scrolls to the control of the last <see cref="ScrollIntoView"/> or <see cref="ScrollToTop"/>. Call after the layout.</summary>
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

        var place = target.Control.Call(static (control, _) => control.PlaceToShow, this, otherwise: target.Control.Place);
        var hasScrolled = false;

        for (var area = FindArea(target.Control); area != null; area = FindArea(area))
        {
            var position = area.ScrollPosition;
            place = target.IsAtTop ? area.ScrollToTop(this, place, target.IsSmooth) : area.ScrollIntoView(this, place, target.IsSmooth);
            hasScrolled |= area.ScrollPosition != position;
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
    public void Copy(string text)
    {
        CopyCount++;
        CopiedText = text;
    }

    /// <summary>Copies a long text once a job has created it, unless another text was copied meanwhile.</summary>
    /// <param name="createText">Callback that creates the text, on any thread.</param>
    /// <param name="jobs">Owner of the job.</param>
    internal void CopyLater(Func<string> createText, JobOwner jobs)
    {
        CopyCount++;
        var number = CopyCount;
        jobs.Start("Copy text", job => CopyAsync(createText, number, job));
    }

    private async Task CopyAsync(Func<string> createText, int number, Job job)
    {
        try
        {
            var text = await job.Run(createText);

            if (number == CopyCount)
            {
                CopiedText = text;
            }
        }
        catch (OutOfMemoryException e)
        {
            // Also thrown for a text that is too long for a string
            throw new InvalidOperationException("The selected text is too long to copy.", e);
        }
    }

    /// <summary>Presses Ctrl+V for a control after the frame, with the text that the clipboard has then.</summary>
    internal void Paste(Control target) => RequestedPastes.Enqueue(new InputEvent
    {
        Kind = InputKind.KeyPressed,
        Key = Key.V,
        Modifiers = KeyModifiers.Ctrl,
        PasteTarget = target,
    });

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

        control.Page = Current.Page;
        control.Role = role;
        control.Name = name;
        control.Scale = Scale;
        control.IsEnabled = !Current.IsDisabled;

        // Not for labels, or for the icon and text of a button, which would take the tooltip from the button
        control.DisabledReason = control.IsInteractive ? Current.DisabledReason : null;

        control.IsHiddenByView = Current.IsHidden;
        control.IsBlocked = Current.IsBlocked;
        control.IsBehind = Current.IsBehind;

        if (control.IsInFold && !Current.IsInFold)
        {
            // Takes input before the next layout places the control again
            control.IsHiddenByLayout = false;
        }

        control.IsInFold = Current.IsInFold;
        control.Dialog = Current.Dialog;
        control.IsInPopup = Current.IsInPopup;
        control.IsInToolbar = IsInToolbar;
        control.GroupName = GroupName;
        control.RowName = RowName;
        control.FixedLook = null;
        control.Element = AddElement(style, control);

        if (!control.IsInteractive)
        {
            return control;
        }

        control.FixedLook = FixedLook;
        FixedLook = null;

        if (IsMainNext)
        {
            Current.Page.Main = control;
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
        Current.IsInFold |= control.IsFolded;
        return scope;
    }

    /// <summary>Begins a dialog, which has a separate layout.</summary>
    internal Scope EnterDialog(Dialog dialog, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var scope = Open(file, line, isContainer: false);
        Current.Dialog = dialog;
        dialog.Layout.Begin(Scale);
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
        Current.IsInPopup = true;
        Parent = opener;

        var popup = Add<T>(role, opener.Name, file, line, style);
        Layout.Enter(popup.Element);
        Parent = popup;
        GroupName = null;
        RowName = null;
        IsInToolbar = false;
        return scope;
    }

    /// <summary>Adds a container with any layout, for containers that belong to a control.</summary>
    internal Scope OpenContainer(LayoutStyle style, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        Layout.Enter(AddElement(style));
#if DEBUG
        Layout.SetSource(file, line);
#endif
        return Open(file, line, isContainer: true);
    }

    /// <summary>Adds an element with the limit from <see cref="NextMaxWidth"/> and the turn from <see cref="NextHideOrder"/>.</summary>
    private int AddElement(LayoutStyle style, Control? control = null)
    {
        if (MaxWidth != null)
        {
            style = style with { Width = style.Width with { Largest = MaxWidth } };
            MaxWidth = null;
        }

        if (HideOrder > 0)
        {
            style = style with { HideOrder = HideOrder };
            HideOrder = 0;
        }

        return Layout.Add(style, control, Current.IsBehind);
    }

    private Scope Open(string file, int line, bool isContainer)
    {
        OpenScopes.Add(new OpenScope(file, line, Current, isContainer));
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
            // Before the context changes, which selects the layout
            Layout.Leave();
        }

        Current = scope.Outer;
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
        page.Main = null;

        BuiltNodes.Add(page.Root);
        BuiltPages.Add(page);
        Parent = page.Root;
        Current.Page = page;
    }
}
