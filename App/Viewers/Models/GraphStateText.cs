using System.Globalization;
using ValveResourceFormat.ResourceTypes.ModelAnimation2;

namespace ValveResourceFormat.App.Viewers;

/// <summary>Text over the picture about the last update of an animation graph, which changes in each frame. Viewer thread only.</summary>
internal sealed class GraphStateText
{
    /// <summary>Largest number of characters about the graph. Lines that no longer fit are left out.</summary>
    private const int Capacity = 16384;

    private const string Spaces = "                    ";

    /// <summary>Characters of the last text, kept so that a frame allocates nothing.</summary>
    private char[] Buffer = [];

    /// <summary>Writes the time of each graph in the last update, the sampled clips, and another text below.</summary>
    /// <param name="graph">Graph that records the details of its updates.</param>
    /// <param name="textBelow">Text that follows.</param>
    /// <returns>Text that stays valid until the next call.</returns>
    public ReadOnlyMemory<char> Format(AnimationGraph graph, string textBelow)
    {
        var largestLength = Capacity + textBelow.Length;

        if (Buffer.Length < largestLength)
        {
            Buffer = new char[largestLength];
        }

        var text = Buffer.AsSpan(0, Capacity);
        var timings = graph.GraphTimings;
        var clips = graph.SampledClips;

        text.TryWrite($"AnimGraph2\n", out var length);

        // By index, because the enumerator of an interface is an object
        for (var i = 0; i < timings.Count; i++)
        {
            var timing = timings[i];
            var indent = Spaces.AsSpan(0, Math.Min(timing.Depth * 2, Spaces.Length));
            text[length..].TryWrite(CultureInfo.InvariantCulture, $"{indent}{timing.GraphName,-48} {timing.Duration.TotalMicroseconds,8:0.0} us\n", out var written);
            length += written;
        }

        text[length..].TryWrite($"\n", out var emptyLine);
        length += emptyLine;

        for (var i = 0; i < clips.Count; i++)
        {
            var clip = clips[i];
            text[length..].TryWrite(CultureInfo.InvariantCulture, $"{clip.Name,-80} {clip.Time,6:0.00} / {clip.Duration:0.00}\n", out var written);
            length += written;
        }

        text[length..].TryWrite($"\n", out emptyLine);
        length += emptyLine;

        textBelow.CopyTo(Buffer.AsSpan(length));
        return Buffer.AsMemory(0, length + textBelow.Length);
    }
}
