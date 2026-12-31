namespace ValveResourceFormat.UI.Syntax;

/// <summary>Result of <see cref="SyntaxRegion.FindEnd"/>.</summary>
internal enum RegionEnd
{
    /// <summary>The end is behind the searched part of the text.</summary>
    NotReached,

    /// <summary>The region has ended.</summary>
    Closed,

    /// <summary>The line or text ends without a closer.</summary>
    Missing,
}
