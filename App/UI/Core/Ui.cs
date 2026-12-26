using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Source2Viewer.UI.Drawing;
using Source2Viewer.UI.Text;

namespace Source2Viewer.UI.Core;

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
    /// <param name="IsDisabled">Whether the controls after the scope are disabled.</param>
    /// <param name="IsHidden">Whether the controls after the scope are hidden.</param>
    /// <param name="IsContainer">Whether the scope has an element in the layout.</param>
    private readonly record struct OpenScope(string File, int Line, Node Parent, Page Page, string? GroupName, string? RowName, bool IsDisabled, bool IsHidden, bool IsContainer);

    private readonly Layout ShownLayout;

    /// <summary>Layout of the hidden controls, which is never calculated.</summary>
    private readonly Layout HiddenLayout = new();

    private readonly List<OpenScope> OpenScopes = [];
    private readonly List<Node> BuiltNodes = [];
    private readonly List<Page> BuiltPages = [];

    /// <summary>Parent of the controls that are built next.</summary>
    private Node Parent = new();

    /// <summary>Page of the controls that are built next.</summary>
    private Page CurrentPage = new();

    /// <summary>Whether the controls that are built next are disabled.</summary>
    private bool IsDisabled;

    /// <summary>Whether the controls that are built next are hidden.</summary>
    private bool IsHidden;

    private Layout Layout => IsHidden ? HiddenLayout : ShownLayout;

    /// <summary>Number of the current build. Unique across all windows, because a page can move to another window.</summary>
    private long Build;

    /// <summary>Limit from <see cref="NextMaxWidth"/>, or null.</summary>
    private int? MaxWidth;

    /// <summary>Whether <see cref="NextIsMain"/> was called for the next control.</summary>
    private bool IsMainNext;

    /// <summary>Look from <see cref="NextLooks"/>, or null.</summary>
    private ControlLook? FixedLook;

    /// <summary>Time of the frame, for delays and animations. Only the difference between two times is meaningful.</summary>
    public TimeSpan Time { get; internal set; }

    /// <summary>Title for the controls that are built next until the current scope closes, or null.</summary>
    internal string? GroupName { get; set; }

    /// <summary>Visible name of the controls that are built next until the current scope closes, or null. Set by a named row.</summary>
    internal string? RowName { get; set; }

    internal Fonts Fonts { get; }

    internal Scale Scale { get; private set; }

    /// <inheritdoc cref="UiWindow.InputSettings"/>
    internal InputSettings InputSettings { get; set; }

    internal bool IsWindowActive { get; set; } = true;

    /// <summary>Last text passed to <see cref="Copy"/>, or null.</summary>
    internal string? CopiedText { get; set; }

    /// <summary>Whether <see cref="EndComposition"/> was called.</summary>
    internal bool HasEndedComposition { get; set; }

    /// <summary>Earliest time passed to <see cref="WakeAt"/> in the last build, or null.</summary>
    internal TimeSpan? WakeTime { get; private set; }

    /// <summary>All controls, items and page roots of the last build, in build order. The first one is the page of the window.</summary>
    internal ReadOnlySpan<Node> Nodes => CollectionsMarshal.AsSpan(BuiltNodes);

    /// <summary>All pages of the last build, in build order.</summary>
    internal ReadOnlySpan<Page> Pages => CollectionsMarshal.AsSpan(BuiltPages);

    internal Ui(Layout layout, Fonts fonts)
    {
        ShownLayout = layout;
        Fonts = fonts;
    }

    internal void Begin(Page page, Scale scale, TimeSpan time, long build)
    {
        Build = build;
        Scale = scale;
        Time = time;
        WakeTime = null;
        MaxWidth = null;
        IsMainNext = false;
        FixedLook = null;
        IsDisabled = false;
        IsHidden = false;
        GroupName = null;
        RowName = null;
        HiddenLayout.Begin(scale);
        OpenScopes.Clear();
        BuiltNodes.Clear();
        BuiltPages.Clear();
        EnterPage(page);
    }

    /// <summary>Checks that all scopes were closed.</summary>
    internal void End() => ThrowIfOpen(0);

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

    /// <summary>Adds flexible space, which moves the following content to the end of a row.</summary>
    public void Space() => Layout.Add(new LayoutStyle { Width = Sizing.Grow });

    /// <summary>Limits the width of the next control or container, in pixels at 100% scale.</summary>
    public void NextMaxWidth(int width) => MaxWidth = width;

    /// <summary>Makes the next control the main one of its page, for <see cref="Page.FocusMain"/>.</summary>
    public void NextIsMain() => IsMainNext = true;

    /// <summary>Draws the next control with a fixed look, to compare all looks side by side. The control still takes input.</summary>
    public void NextLooks(ControlLook look) => FixedLook = look;

    /// <summary>Disables all controls inside, which stay visible but take no input.</summary>
    /// <param name="isDisabled">Whether to disable the controls. False changes nothing, also inside of a disabled scope.</param>
    public Scope Disable(bool isDisabled, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var scope = Open(file, line, isContainer: false);
        IsDisabled |= isDisabled;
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

    /// <summary>Requests a frame at the given time, even when nothing else happens until then.</summary>
    public void WakeAt(TimeSpan time)
    {
        if (WakeTime == null || time < WakeTime)
        {
            WakeTime = time;
        }
    }

    /// <summary>Copies a text to the clipboard after the frame.</summary>
    internal void Copy(string text) => CopiedText = text;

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
        control.IsHidden = IsHidden;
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

    /// <summary>Adds a container with any layout, for containers that belong to a control.</summary>
    internal Scope OpenContainer(LayoutStyle style, string file, int line)
    {
        Layout.Enter(AddElement(style));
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
        OpenScopes.Add(new OpenScope(file, line, Parent, CurrentPage, GroupName, RowName, IsDisabled, IsHidden, isContainer));
        return new Scope(this, OpenScopes.Count);
    }

    /// <summary>Closes the innermost scope.</summary>
    /// <param name="depth">Expected number of open scopes.</param>
    internal void Close(int depth)
    {
        ThrowIfOpen(depth);

        var scope = OpenScopes[^1];
        OpenScopes.RemoveAt(OpenScopes.Count - 1);
        Parent = scope.Parent;
        CurrentPage = scope.Page;
        GroupName = scope.GroupName;
        RowName = scope.RowName;
        IsDisabled = scope.IsDisabled;
        IsHidden = scope.IsHidden;

        if (scope.IsContainer)
        {
            Layout.Leave();
        }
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
