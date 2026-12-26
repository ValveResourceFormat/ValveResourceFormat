using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;

namespace Source2Viewer.UI.Core;

/// <summary>Builds the containers and controls of a <see cref="UiWindow"/>.</summary>
public sealed class Ui
{
    /// <summary>Scope that has not been closed yet.</summary>
    /// <param name="File">Source file that opened the scope.</param>
    /// <param name="Line">Source line that opened the scope.</param>
    /// <param name="Parent">Parent of the controls after the scope.</param>
    /// <param name="IsContainer">Whether the scope has an element in the layout.</param>
    private readonly record struct OpenScope(string File, int Line, Node Parent, bool IsContainer);

    /// <summary>Number of the last build. Unique across all windows, because a page can move to another window.</summary>
    private static long LastBuild;

    private readonly Layout Layout;
    private readonly List<OpenScope> OpenScopes = [];
    private readonly List<Node> BuiltNodes = [];

    /// <summary>Parent of the controls that are built next.</summary>
    private Node Parent = new();

    private long Build;

    /// <summary>Time of the frame, for delays and animations. Only the difference between two times is meaningful.</summary>
    public TimeSpan Time { get; private set; }

    /// <summary>Earliest time passed to <see cref="WakeAt"/> in the last build, or null.</summary>
    internal TimeSpan? WakeTime { get; private set; }

    /// <summary>All controls and items of the last build, in build order.</summary>
    internal ReadOnlySpan<Node> Nodes => CollectionsMarshal.AsSpan(BuiltNodes);

    internal Ui(Layout layout)
    {
        Layout = layout;
    }

    internal void Begin(Page page, TimeSpan time)
    {
        Build = Interlocked.Increment(ref LastBuild);
        Time = time;
        WakeTime = null;
        OpenScopes.Clear();
        BuiltNodes.Clear();
        EnterPage(page);
    }

    /// <summary>Checks that all scopes were closed, and removes the items that the build left out.</summary>
    internal void End()
    {
        ThrowIfOpen(0);

        foreach (var node in BuiltNodes)
        {
            node.RemoveOldItems(Build);
        }
    }

    /// <summary>Arranges the content from left to right.</summary>
    /// <param name="wraps">Whether content that doesn't fit wraps to the next line. The lines are only as high as the content, without free height to grow into.</param>
    public Scope Row(bool wraps = false, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
        => OpenContainer(wraps ? Arrangement.WrappingRow : Arrangement.Row, file, line);

    /// <summary>Arranges the content from top to bottom.</summary>
    public Scope Column([CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
        => OpenContainer(Arrangement.Column, file, line);

    /// <summary>Arranges rows from top to bottom, with all labels in one column.</summary>
    public Scope Form([CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
        => OpenContainer(Arrangement.Form, file, line);

    /// <summary>Adds flexible space, which moves the following content to the end of a row.</summary>
    public void Space() => Layout.Add(new LayoutStyle { Width = Sizing.Grow });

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

    /// <summary>Adds a control to the current container, with the state from the last build.</summary>
    /// <param name="role">Kind of the control.</param>
    /// <param name="name">Name for automation.</param>
    /// <param name="file">Source file of the view that builds the control.</param>
    /// <param name="line">Line of the view that builds the control.</param>
    /// <param name="style">Layout options of the control.</param>
    internal T Add<T>(Role role, string name, string file, int line, in LayoutStyle style = default) where T : Control, new()
    {
        var control = GetNode<T>(file, line, item: null);

        control.Role = role;
        control.Name = name;
        control.Element = Layout.Add(style, control);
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

    private Scope OpenContainer(Arrangement arrangement, string file, int line)
    {
        var element = Layout.Add(new LayoutStyle { Arrangement = arrangement });
        Layout.Enter(element);
        return Open(file, line, isContainer: true);
    }

    private Scope Open(string file, int line, bool isContainer)
    {
        OpenScopes.Add(new OpenScope(file, line, Parent, isContainer));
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
            throw new InvalidOperationException($"The scope of {scope.File}:{scope.Line} was not closed. Put a \"using\" with braces around what belongs into it.");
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
        BuiltNodes.Add(page.Root);
        Parent = page.Root;
    }
}
