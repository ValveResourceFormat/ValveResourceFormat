namespace ValveResourceFormat.UI.Core;

/// <summary>Space between the edges and the content of an element, at 100% scale.</summary>
internal readonly record struct Edges(int Left, int Top, int Right, int Bottom)
{
    public Edges(int all) : this(all, all, all, all)
    {
    }
}
