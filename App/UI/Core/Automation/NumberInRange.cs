namespace ValveResourceFormat.UI.Core;

/// <summary>Number that a control shows, for automation and screen readers.</summary>
/// <param name="Value">Number of the view, which can be outside of the limits.</param>
/// <param name="Smallest">Lowest number that the user can set.</param>
/// <param name="Largest">Highest number that the user can set.</param>
/// <param name="IsWhole">Whether the user can only set whole numbers.</param>
public readonly record struct NumberInRange(double Value, double Smallest, double Largest, bool IsWhole)
{
    /// <summary>Whether the user can only set the numbers from <see cref="Smallest"/> to <see cref="Largest"/>, or else any <see cref="float"/>.</summary>
    public bool HasLimits => Largest < float.MaxValue;
}
