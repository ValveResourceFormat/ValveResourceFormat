namespace ValveResourceFormat.UI.Controls;

/// <summary>Choice or entry of the user in a <see cref="PathFieldControl.PathField"/>. The default is neither.</summary>
/// <param name="Name">Index of the name that the user has chosen, or null.</param>
/// <param name="Entered">Path that the user has typed and submitted, or null.</param>
/// <param name="IsCrossPressed">Whether the user has pressed the cross behind the names.</param>
/// <param name="IsEditing">Whether the path shows as a text field, in each build.</param>
public readonly record struct PathResult(int? Name, string? Entered, bool IsCrossPressed = false, bool IsEditing = false);
