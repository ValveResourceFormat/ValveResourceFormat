namespace ValveResourceFormat.App.Graphs;

/// <summary>State of a node that outline and shadow show.</summary>
internal enum NodeLook
{
    Normal,

    /// <summary>Under the pointer.</summary>
    Hovered,

    Selected,

    /// <summary>Feeds the selected node.</summary>
    Input,

    /// <summary>Gets something from the selected node.</summary>
    Output,

    /// <summary>At an end of the selected wire, or both <see cref="Input"/> and <see cref="Output"/>.</summary>
    Connected,
}
