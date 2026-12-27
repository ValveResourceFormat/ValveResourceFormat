using System.Globalization;

namespace ValveResourceFormat.UI.Core;

/// <summary>
/// Control, item or page root that keeps state between builds.
/// Identified by the parent, the type, the source line of the call, and the object of an item.
/// </summary>
internal class Node
{
    private readonly List<Node> Children = [];

    /// <summary>Index in <see cref="Children"/> where the next search starts, because most builds keep the order of the last one.</summary>
    private int NextChild;

    private string File = string.Empty;
    private int Line;
    private object? Item;

    /// <summary>
    /// Control, item or page root that contains the node, or null for the page of a window.
    /// Changes only for a page root, because a page can move.
    /// </summary>
    public Node? Parent { get; set; }

    /// <summary>Number of the last build that contained the node.</summary>
    public long LastBuild { get; set; }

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
            Children.Add(child);
            NextChild = Children.Count;
        }

        if (child.LastBuild == build)
        {
            throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, $"{file}:{line} is built twice under the same parent. Put each of them into a \"using (ui.Item(...))\" with an object of its own."));
        }

        child.LastBuild = build;
        return child;
    }

    private T? FindChild<T>(string file, int line, object? item) where T : Node
    {
        for (var i = 0; i < Children.Count; i++)
        {
            var index = (NextChild + i) % Children.Count;

            var child = Children[index];

            // Compare the exact type, because one line can build both a control and a derived one
            if (child.GetType() == typeof(T) && child.Line == line && child.File == file && IsSameItem(child.Item, item))
            {
                NextChild = index + 1;
                return (T)child;
            }
        }

        return null;
    }

    /// <summary>Compares strings by their content, and all other objects by reference.</summary>
    private static bool IsSameItem(object? first, object? second)
        => ReferenceEquals(first, second) || (first is string firstText && second is string secondText && firstText == secondText);

    /// <summary>Removes the items that the build left out, with all controls inside. Other controls stay.</summary>
    public void RemoveOldItems(long build)
    {
        for (var i = Children.Count - 1; i >= 0; i--)
        {
            if (Children[i] is ItemNode && Children[i].LastBuild != build)
            {
                Children.RemoveAt(i);
            }
        }
    }
}
