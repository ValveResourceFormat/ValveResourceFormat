namespace Source2Viewer.UI.Core;

/// <summary>
/// Something that the next build finds again: a control, an item, or the root of a page. A build knows it by its
/// parent, the line of the code that builds it, and the object of an item.
/// </summary>
internal class Node
{
    private readonly List<Node> Children = [];

    /// <summary>Index in <see cref="Children"/> behind the child that was found last, because they mostly come in the same order again.</summary>
    private int NextChild;

    private string File = string.Empty;
    private int Line;
    private object? Item;

    /// <summary>Number of the last build that had this node.</summary>
    public long LastBuild { get; set; }

    /// <summary>Finds the child of an earlier build, or makes a new one.</summary>
    /// <param name="file">Source file of the call that builds the child.</param>
    /// <param name="line">Line of that call.</param>
    /// <param name="item">The object of an item, or null for a control.</param>
    /// <param name="build">Number of the current build.</param>
    public T GetChild<T>(string file, int line, object? item, long build) where T : Node, new()
    {
        var child = FindChild<T>(file, line, item);

        if (child == null)
        {
            child = new T { File = file, Line = line, Item = item };
            Children.Add(child);
            NextChild = Children.Count;
        }

        if (child.LastBuild == build)
        {
            throw new InvalidOperationException($"{file}:{line} is built twice under the same parent. Put each of them into a \"using (ui.Item(...))\" with an object of its own.");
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

            // One line can build controls of different types, of which one may inherit from the other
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

    /// <summary>Forgets the items that a build of this node left out, with everything inside of them. Controls stay.</summary>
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
