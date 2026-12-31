using System.Globalization;
using System.Runtime.InteropServices;

namespace ValveResourceFormat.UI.Core;

/// <summary>
/// Control, item or page root that keeps state between builds.
/// Identified by the parent, the type, the source line of the call, and the object of an item.
/// </summary>
internal class Node
{
    /// <summary>Children in the order of the last build. Left out ones are at the end.</summary>
    private readonly List<Node> Children = [];

    /// <summary>Number of children that the current build has found or created, which are the first ones in <see cref="Children"/>.</summary>
    private int BuiltChildren;

    private string File = string.Empty;
    private int Line;

    /// <summary>Object of an item. Null for a control, and once <see cref="RemoveOldItems"/> has removed the item.</summary>
    public object? Item { get; private set; }

    /// <summary>
    /// Control, item or page root that contains the node, or null for the page of a window.
    /// Changes only for a page root, because a page can move.
    /// </summary>
    public virtual Node? Parent { get; set; }

    /// <summary>Closest control or page root around the node, or null for the page of a window.</summary>
    public Node? Container
    {
        get
        {
            var node = Parent;

            while (node is ItemNode)
            {
                node = node.Parent;
            }

            return node;
        }
    }

    /// <summary>Number of the last build that contained the node. Set at the start of the node, before the children.</summary>
    public long LastBuild
    {
        get;
        set
        {
            field = value;
            BuiltChildren = 0;
        }
    }

#if DEBUG
    /// <summary>Call that builds the node.</summary>
    public SourceLine Source => new(File, Line);
#endif

    /// <summary>Finds the child of an earlier build, or creates a new one.</summary>
    /// <param name="file">Source file of the call that builds the child.</param>
    /// <param name="line">Source line of the call that builds the child.</param>
    /// <param name="item">Object of an item, or null for a control.</param>
    /// <param name="build">Number of the current build.</param>
    public T GetChild<T>(string file, int line, object? item, long build) where T : Node, new()
    {
        var child = FindChild<T>(file, line, item);

        if (child == null)
        {
            child = new T { File = file, Line = line, Item = item, Parent = this };
            Children.Insert(BuiltChildren, child);
        }

        if (child.LastBuild == build)
        {
            throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, $"{file}:{line} is built twice under the same parent. Put each of them into a \"using (ui.Item(...))\" with an object of its own."));
        }

        child.LastBuild = build;
        BuiltChildren++;
        return child;
    }

    /// <summary>Finds a child, and moves it behind the others of the current build. The next build then finds each one at once.</summary>
    private T? FindChild<T>(string file, int line, object? item) where T : Node
    {
        for (var i = 0; i < Children.Count; i++)
        {
            var index = (BuiltChildren + i) % Children.Count;
            var child = Children[index];

            // Compare the exact type, because one line can build both a control and a derived one
            if (child.GetType() == typeof(T) && child.Line == line && child.File == file && IsSameItem(child.Item, item))
            {
                if (index > BuiltChildren)
                {
                    var children = CollectionsMarshal.AsSpan(Children);
                    children[BuiltChildren..index].CopyTo(children[(BuiltChildren + 1)..]);
                    children[BuiltChildren] = child;
                }

                return (T)child;
            }
        }

        return null;
    }

    /// <summary>Compares strings by their content, and all other objects by reference.</summary>
    private static bool IsSameItem(object? first, object? second)
        => ReferenceEquals(first, second) || (first is string firstText && second is string secondText && firstText == secondText);

    /// <summary>Removes the items that the build left out, with all controls inside. Other controls stay, but lose the items inside of them too.</summary>
    public void RemoveOldItems(long build)
    {
        for (var i = Children.Count - 1; i >= 0; i--)
        {
            var child = Children[i];

            if (child.LastBuild == build)
            {
                continue;
            }

            if (child is ItemNode)
            {
                child.Remove();
                Children.RemoveAt(i);
            }
            else
            {
                child.OnLeftOut();
                child.RemoveOldItems(build);
            }
        }
    }

    /// <summary>
    /// Clears objects of the view that the control compares in each build, which <see cref="Control.BeforeBuild"/> has to keep.
    /// Called after each shown build that leaves out the node.
    /// </summary>
    protected virtual void OnLeftOut()
    {
    }

    /// <summary>Lets go of <see cref="Item"/>, and of the items and controls inside.</summary>
    private void Remove()
    {
        Item = null;
        OnLeftOut();

        foreach (var child in Children)
        {
            child.Remove();
        }

        Children.Clear();
    }
}
