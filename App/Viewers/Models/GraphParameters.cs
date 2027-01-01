using System.Globalization;
using System.Linq;
using ValveResourceFormat.App.Drawing;
using ValveResourceFormat.Renderer.Editor;
using ValveResourceFormat.ResourceTypes.ModelAnimation2;

namespace ValveResourceFormat.App.Viewers;

/// <summary>Parameters of an animation graph for the sidebar, which keep their values while something else plays. Create on the viewer thread during the load.</summary>
internal sealed class GraphParameters
{
    private const string UnsetIdText = "(none)";

    private readonly ViewerValues Values;
    private readonly AnimationGraph Graph;

    /// <summary>Sections from top to bottom, without empty ones.</summary>
    public GraphSection[] Sections { get; }

    /// <summary>Gizmos of the vectors and targets. Viewer thread only.</summary>
    public List<AnimationGraphGizmos.Binding> Gizmos { get; } = [];

    /// <param name="values">Values of the viewer.</param>
    /// <param name="graph">Graph with the values to start with.</param>
    public GraphParameters(ViewerValues values, AnimationGraph graph)
    {
        Values = values;
        Graph = graph;

        GraphSection[] sections =
        [
            new("VALUES", Create(graph.FloatParameters, CreateNumber)),
            new("IDENTIFIERS", Create(graph.IdParameters, CreateIdentifier)),
            new("FLAGS", Create(graph.BoolParameters, CreateFlag)),
            new("VECTORS", Create(graph.VectorParameters, CreateVector)),
            new("TARGETS", Create(graph.TargetParameters, CreateTarget)),
        ];
        Sections = [.. sections.Where(static section => section.Parameters.Length > 0)];
    }

    private static GraphParameter[] Create<T>(Dictionary<string, T> parameters, Func<string, GraphParameter> create)
        => [.. parameters.Keys.Order(StringComparer.OrdinalIgnoreCase).Select(create)];

    private GraphParameter CreateNumber(string name)
    {
        var numbers = Graph.FloatParameters;
        var range = Graph.GetFloatParameterRange(name) ?? GuessRange(name);

        if (range is { IsDiscrete: true } states)
        {
            return CreateState(name, (int)states.Min, (int)states.Max);
        }

        var number = Values.Add(() => numbers[name], value => numbers[name] = value);

        if (range is not { } known)
        {
            return new GraphParameter.Number(name, number);
        }

        return new GraphParameter.Ranged(name, number, known.IsWholeNumber) { Min = known.Min, Max = known.Max };
    }

    /// <summary>Guesses the range of a number that the graph only passes on, such as to an aim node.</summary>
    private static FloatParameterRange? GuessRange(string name)
    {
        if (name.Contains("angle", StringComparison.OrdinalIgnoreCase))
        {
            return new FloatParameterRange(-180f, 180f, IsWholeNumber: false, IsDiscrete: false);
        }

        if (name.Contains("amount", StringComparison.OrdinalIgnoreCase))
        {
            return new FloatParameterRange(0f, 1f, IsWholeNumber: false, IsDiscrete: false);
        }

        return null;
    }

    /// <summary>Creates a choice between all whole numbers of a range.</summary>
    private GraphParameter.Choice CreateState(string name, int min, int max)
    {
        var numbers = Graph.FloatParameters;
        var items = new string[max - min + 1];

        for (var i = 0; i < items.Length; i++)
        {
            items[i] = (min + i).ToString(CultureInfo.InvariantCulture);
        }

        int Read()
        {
            var index = numbers[name] - min;
            var isItem = float.IsInteger(index) && index >= 0 && index < items.Length;
            return isItem ? (int)index : -1;
        }

        return new GraphParameter.Choice(name, Values.Add(Read, index => numbers[name] = min + index), items);
    }

    private GraphParameter.Choice CreateIdentifier(string name)
    {
        var ids = Graph.IdParameters;
        string[] items = [UnsetIdText, .. Graph.GetParameterIdOptions(name).Order(StringComparer.Ordinal)];

        // An unset identifier is empty
        int Read() => ids[name].Length == 0 ? 0 : Array.IndexOf(items, ids[name]);
        void Choose(int index) => ids[name] = index == 0 ? string.Empty : items[index];

        return new GraphParameter.Choice(name, Values.Add(Read, Choose), items);
    }

    private GraphParameter.Flag CreateFlag(string name)
    {
        // SignalBoolParameter turns on the entry in BoolParameters until the next update, which a pause delays
        var isOn = Graph.BoolParameters[name];

        void Turn(bool isTurnedOn)
        {
            isOn = isTurnedOn;
            Graph.BoolParameters[name] = isTurnedOn;
        }

        return new GraphParameter.Flag(name, Values.Add(() => isOn, Turn), () => Values.Send(() => Graph.SignalBoolParameter(name)));
    }

    private GraphParameter.Place CreateVector(string name)
    {
        var vectors = Graph.VectorParameters;
        var binding = AddGizmo(name, isTarget: false);

        var vector = Values.Add(() => vectors[name], value =>
        {
            vectors[name] = value;
            binding.Initialized = true;
        });

        return new GraphParameter.Place(name, vector, AddCheck(binding), () => Values.Send(() => binding.ResetPending = true));
    }

    private GraphParameter.Place CreateTarget(string name)
    {
        var binding = AddGizmo(name, isTarget: true);
        return new GraphParameter.Place(name, null, AddCheck(binding), () => Values.Send(() => Graph.TargetParameters[name] = null));
    }

    private AnimationGraphGizmos.Binding AddGizmo(string name, bool isTarget)
    {
        var binding = new AnimationGraphGizmos.Binding(name, isTarget);
        Gizmos.Add(binding);
        return binding;
    }

    private ViewerValue<bool> AddCheck(AnimationGraphGizmos.Binding binding)
        => Values.Add(() => binding.Gizmo.Visible, isVisible => binding.Gizmo.Visible = isVisible);
}
