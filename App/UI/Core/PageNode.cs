namespace ValveResourceFormat.UI.Core;

/// <summary>Root of a <see cref="Core.Page"/>. Refers weakly to the parent, because the page can outlive the page around it.</summary>
/// <param name="page">Page that the root belongs to.</param>
internal sealed class PageNode(Page page) : Node
{
    private readonly WeakReference<Node?> WeakParent = new(null);

    public Page Page { get; } = page;

    public override Node? Parent
    {
        get => WeakParent.TryGetTarget(out var parent) ? parent : null;
        set => WeakParent.SetTarget(value);
    }

    /// <summary>Finds the page around, as of the last build. Null for the page of a window.</summary>
    public Page? FindOuterPage()
    {
        var node = Parent;

        while (node is not (null or PageNode))
        {
            node = node.Parent;
        }

        return (node as PageNode)?.Page;
    }
}
