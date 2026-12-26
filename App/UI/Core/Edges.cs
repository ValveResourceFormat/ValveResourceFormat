namespace Source2Viewer.UI.Core;

/// <summary>Space between the edges of an element and its content, at 100% scale.</summary>
/// <param name="Left">Space at the left.</param>
/// <param name="Top">Space at the top.</param>
/// <param name="Right">Space at the right.</param>
/// <param name="Bottom">Space at the bottom.</param>
internal readonly record struct Edges(int Left, int Top, int Right, int Bottom)
{
    public Edges(int all) : this(all, all, all, all)
    {
    }
}
