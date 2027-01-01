using System.Drawing;
using ValveResourceFormat.Graphs;

namespace ValveResourceFormat.App.Graphs;

/// <summary>Target of the context menu of a graph. Only the viewer thread reads the content of <see cref="Node"/>.</summary>
/// <param name="Position">Pixel of the picture that the menu opens at.</param>
/// <param name="IsByKey">Whether a key opens the menu.</param>
/// <param name="Node">Node to pass back to the viewer, or null for a wire and an empty place.</param>
internal sealed record GraphMenu(Point Position, bool IsByKey, GraphNode? Node = null)
{
    /// <summary>Path of the file that the node names, or null.</summary>
    public string? Path { get; init; }

    /// <summary>Whether <see cref="Node"/> has an island of its own beside others.</summary>
    public bool HasOtherIslands { get; init; }

    /// <summary>Last part of <see cref="GraphNode.GroupPath"/>, or null without a group.</summary>
    public string? GroupName { get; init; }
}
