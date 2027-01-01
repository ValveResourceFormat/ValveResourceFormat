using System.Collections.Frozen;
using System.IO;
using System.Linq;

namespace ValveResourceFormat.App.Viewers;

/// <summary>Animation graphs of a model, and the animations below a header for each folder. Never changes, so any thread can read the list.</summary>
internal sealed class AnimationList
{
    /// <summary>Text of the header above animations without a folder.</summary>
    private const string Ungrouped = "Ungrouped";

    /// <summary>Index of the first graph, behind the bind pose and the header of the graphs.</summary>
    private const int FirstGraph = 2;

    private readonly int GraphCount;

    /// <summary>Full name of the animation behind each of the <see cref="Texts"/>. Null for a header, a graph and the bind pose.</summary>
    private readonly string?[] Animations;

    /// <summary>Texts of all items and headers. The first item is the bind pose. Two items can have the same text.</summary>
    public string[] Texts { get; }

    /// <summary>Indices of the headers in <see cref="Texts"/>.</summary>
    public FrozenSet<int> Headers { get; }

    /// <param name="graphs">Names of the graphs.</param>
    /// <param name="animations">Full names of the animations.</param>
    /// <param name="folders">Folder of each animation in the list of folders of the model. Any other one is in the folder of its path.</param>
    public AnimationList(IReadOnlyCollection<string> graphs, IReadOnlyCollection<string> animations, IReadOnlyDictionary<string, string> folders)
    {
        var suffix = animations.Count == 1 ? "animation" : "animations";
        var bindPose = animations.Count == 0 ? "(bind pose)" : $"({animations.Count} {suffix} available)";
        var texts = new List<string> { bindPose };
        var names = new List<string?> { null };
        var headers = new List<int>();

        GraphCount = graphs.Count;

        if (GraphCount > 0)
        {
            headers.Add(texts.Count);
            texts.Add("Animation Graphs");
            names.Add(null);
        }

        foreach (var graph in graphs)
        {
            texts.Add(graph);
            names.Add(null);
        }

        var groups = animations
            .GroupBy(animation => GetFolder(animation, folders))
            .OrderBy(static group => group.Key.Length == 0)
            .ThenBy(static group => group.Key, StringComparer.InvariantCulture);

        foreach (var group in groups)
        {
            headers.Add(texts.Count);
            var header = group.Key.Length == 0 ? Ungrouped : group.Key;
            texts.Add(header);
            names.Add(null);

            foreach (var animation in group.Order(StringComparer.InvariantCulture))
            {
                texts.Add(Path.GetFileNameWithoutExtension(animation));
                names.Add(animation);
            }
        }

        Texts = [.. texts];
        Headers = headers.ToFrozenSet();
        Animations = [.. names];
    }

    private static string GetFolder(string animation, IReadOnlyDictionary<string, string> folders)
    {
        if (folders.TryGetValue(animation, out var folder))
        {
            return folder;
        }

        return (Path.GetDirectoryName(animation) ?? string.Empty).Replace('\\', '/');
    }

    /// <summary>Gets the full name of the animation at an index in <see cref="Texts"/>. Null for a graph and the bind pose.</summary>
    public string? GetAnimation(int index) => Animations[index];

    /// <summary>Gets the index among the graphs of the item at an index in <see cref="Texts"/>, or null for anything else.</summary>
    public int? GetGraph(int index)
    {
        var graph = index - FirstGraph;
        return graph >= 0 && graph < GraphCount ? graph : null;
    }

    /// <summary>Gets the index of an animation in <see cref="Texts"/>. Any other name has the index of the bind pose.</summary>
    /// <param name="animation">Full name, without regard to case, or null for the bind pose.</param>
    public int IndexOf(string? animation)
    {
        var index = Array.FindIndex(Animations, name => string.Equals(name, animation, StringComparison.OrdinalIgnoreCase));
        return Math.Max(0, index);
    }
}
