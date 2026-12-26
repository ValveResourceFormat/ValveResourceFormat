namespace ValveResourceFormat.UI.Core;

/// <summary>Position of the children in an element with free space. Children that don't fit always begin at the start.</summary>
internal enum Alignment
{
    /// <summary>Left or top edge.</summary>
    Start,

    Center,

    /// <summary>Right or bottom edge.</summary>
    End,
}
