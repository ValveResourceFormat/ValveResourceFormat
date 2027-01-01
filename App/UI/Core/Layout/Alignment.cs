namespace ValveResourceFormat.UI.Core;

/// <summary>Position of children or lines of text in free space. Children that don't fit always begin at the start.</summary>
public enum Alignment
{
    /// <summary>Left or top edge.</summary>
    Start,

    /// <summary>Middle of the free space.</summary>
    Center,

    /// <summary>Right or bottom edge.</summary>
    End,
}
