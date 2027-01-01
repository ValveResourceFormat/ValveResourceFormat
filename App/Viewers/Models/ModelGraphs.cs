using System.Diagnostics;
using System.IO;
using System.Linq;
using ValveResourceFormat.App.Drawing;
using ValveResourceFormat.Renderer;
using ValveResourceFormat.Renderer.SceneNodes;
using ValveResourceFormat.ResourceTypes.ModelAnimation2;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Controls;

namespace ValveResourceFormat.App.Viewers;

/// <summary>Animation graphs of a model, of which one can play in place of an animation. All methods but <see cref="Step"/> are for the viewer thread.</summary>
internal sealed class ModelGraphs
{
    /// <summary>Time of a <see cref="Step"/> at normal speed, in seconds.</summary>
    private const float StepTime = 1f / 60f;

    private readonly ModelSceneNode Node;

    /// <summary>Graph that plays, published as <see cref="Playing"/>.</summary>
    public ModelGraph? Active { get; private set; }

    private AnimationController Controller => Node.AnimationController;

    /// <summary>Graphs that could be loaded, in the order of the model.</summary>
    public ModelGraph[] All { get; }

    /// <summary>Graph that plays, or null for an animation or the bind pose.</summary>
    public ViewerValue<ModelGraph?> Playing { get; }

    /// <summary>Whether the user has paused the graph. The rest of the scene goes on.</summary>
    public ViewerValue<bool> IsPaused { get; }

    /// <summary>Lines about the last events of the graph, at most <see cref="GraphEvents.LineCount"/>. Empty while none plays.</summary>
    public ViewerValue<ListLine[]> EventLines { get; }

    /// <param name="values">Values of the viewer.</param>
    /// <param name="node">Node of the model, whose clips the graphs use.</param>
    public ModelGraphs(ViewerValues values, ModelSceneNode node)
    {
        Node = node;
        All = LoadAll(values, node);

        Playing = values.Add(() => Active);
        IsPaused = values.Add(() => Controller.IsPaused, isPaused => Controller.IsPaused = isPaused);
        EventLines = values.Add(() => Active?.Events.Lines ?? []);
    }

    private static ModelGraph[] LoadAll(ViewerValues values, ModelSceneNode node)
    {
        var graphs = new List<ModelGraph>();

        // Models list their default graph again under another identifier
        var references = node.AnimationGraphReferences
            .Where(static reference => !string.IsNullOrEmpty(reference.GraphPath))
            .GroupBy(static reference => reference.GraphPath, static reference => reference.Identifier, StringComparer.OrdinalIgnoreCase);

        foreach (var identifiers in references)
        {
            var path = identifiers.Key;

            if (node.LoadAnimationGraph(path) is not { } graph)
            {
                Log.Warn(nameof(GLModelViewer), $"Failed to load animation graph {path}");
                continue;
            }

            SetStartingIds(graph);

            var name = identifiers.FirstOrDefault(static identifier => !string.IsNullOrEmpty(identifier)) ?? Path.GetFileNameWithoutExtension(path);
            graphs.Add(new ModelGraph(name, graph, new GraphParameters(values, graph)));
        }

        return [.. graphs];
    }

    /// <summary>Sets identifiers that the game always sets, so that a character stands: an idle state, ground movement and a direction.</summary>
    private static void SetStartingIds(AnimationGraph graph)
    {
        foreach (var name in graph.IdParameters.Keys.ToArray())
        {
            if (graph.IdParameters[name].Length == 0 && GuessStartingId(name, [.. graph.GetParameterIdOptions(name)]) is { } id)
            {
                graph.IdParameters[name] = id;
            }
        }
    }

    /// <param name="name">Name of the parameter.</param>
    /// <param name="options">Identifiers in the order in which the graph uses them, of which the first match counts.</param>
    private static string? GuessStartingId(string name, string[] options)
    {
        // Only the idle of the parameter itself: "rope_climb_idle" is an action like any other
        var idle = Array.Find(options, option => option == "idle" || option == $"{name}_idle");

        if (idle != null)
        {
            return idle;
        }

        if (name.Contains("type", StringComparison.OrdinalIgnoreCase))
        {
            return Array.Find(options, static option => option.EndsWith("_ground", StringComparison.Ordinal))
                ?? Array.Find(options, static option => option == "default");
        }

        if (name.Contains("direction", StringComparison.OrdinalIgnoreCase))
        {
            return Array.Find(options, static option => option == "W");
        }

        return null;
    }

    /// <summary>Plays a graph from the state in which it was left. The caller then sets pause and speed, because each graph can have another player.</summary>
    /// <param name="graph">Graph to play, or null to end the last one. The last pose then stays until the node gets an animation.</param>
    public void Play(ModelGraph? graph)
    {
        if (graph == Active)
        {
            return;
        }

        Active?.Graph.RecordUpdateDetails = false;
        Active = graph;
        Node.SetAnimationGraph(graph?.Graph);
    }

    /// <summary>Pauses the graph, and moves it on by a short time at the current speed. UI thread only.</summary>
    public void Step() => IsPaused.Set(true, () =>
    {
        Controller.IsPaused = true;
        Controller.StepGraph(StepTime);
    });

    /// <summary>Sets whether the graph that plays records the details for <see cref="GraphStateText"/>. Call in each frame, before the update of the scene.</summary>
    public void Record(bool isOn)
    {
        // Each change drops the details of the last update
        if (Active != null && Active.Graph.RecordUpdateDetails != isOn)
        {
            Active.Graph.RecordUpdateDetails = isOn;
        }
    }

    /// <summary>Updates the events of the graph that plays. Call in each frame, after the update of the scene.</summary>
    public void UpdateEvents() => Active?.Events.Update(Active.Graph.SampledEvents, Stopwatch.GetTimestamp());
}
