using ValveResourceFormat.ResourceTypes.ModelAnimation2;

namespace ValveResourceFormat.App.Viewers;

/// <summary>Animation graph of a model.</summary>
/// <param name="Name">Text in the list of animations.</param>
/// <param name="Graph">Graph with its parameters and state, which stay while something else plays. Viewer thread only.</param>
/// <param name="Parameters">Parameters of <paramref name="Graph"/> that the user changes.</param>
internal sealed record ModelGraph(string Name, AnimationGraph Graph, GraphParameters Parameters)
{
    /// <summary>Last events of the graph. Viewer thread only.</summary>
    public GraphEvents Events { get; } = new();
}
