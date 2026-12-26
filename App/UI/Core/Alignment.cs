namespace Source2Viewer.UI.Core;

/// <summary>Where the children of an element are when it has more space than they need. Without enough space they begin at the start.</summary>
internal enum Alignment
{
    /// <summary>Children are at the left or upper edge.</summary>
    Start,

    Center,

    /// <summary>Children are at the right or lower edge.</summary>
    End,
}
