using ValveResourceFormat.App.Drawing;

namespace ValveResourceFormat.App.Viewers;

/// <summary>Parameter of an animation graph, with a row in the sidebar.</summary>
/// <param name="Name">Name from the file.</param>
internal abstract record GraphParameter(string Name)
{
    /// <summary>Number with a slider, whose range widens for as long as the file is open. UI thread only.</summary>
    /// <param name="IsWhole">Whether the user can only set whole numbers.</param>
    public sealed record Ranged(string Name, ViewerValue<float> Value, bool IsWhole) : GraphParameter(Name)
    {
        /// <summary>Lowest number of the graph, or a lower one that the parameter had.</summary>
        public required float Min { get; set; }

        /// <summary>Highest number of the graph, or a higher one that the parameter had.</summary>
        public required float Max { get; set; }
    }

    /// <summary>Number without a known range.</summary>
    public sealed record Number(string Name, ViewerValue<float> Value) : GraphParameter(Name);

    /// <summary>Identifier, or a number that picks between a few states.</summary>
    /// <param name="Chosen">Index in <paramref name="Items"/>, or -1 for a value that is not among them.</param>
    public sealed record Choice(string Name, ViewerValue<int> Chosen, string[] Items) : GraphParameter(Name);

    /// <summary>Flag that the user turns on, or only for one update of the graph.</summary>
    /// <param name="IsOn">State that the user has chosen, which a signal doesn't change.</param>
    /// <param name="Signal">Callback for the UI thread that turns the flag on for the next update.</param>
    public sealed record Flag(string Name, ViewerValue<bool> IsOn, Action Signal) : GraphParameter(Name);

    /// <summary>Vector or target with a gizmo in the picture.</summary>
    /// <param name="Value">Vector with 0 as the last component, or null for a target, which only the gizmo sets.</param>
    /// <param name="ShowsGizmo">Whether the gizmo shows, once the graph has read the parameter.</param>
    /// <param name="Reset">Callback for the UI thread that puts a vector ahead of the head, or unsets a target.</param>
    public sealed record Place(string Name, ViewerValue<Vector4>? Value, ViewerValue<bool> ShowsGizmo, Action Reset) : GraphParameter(Name);
}
