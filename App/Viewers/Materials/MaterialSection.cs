namespace ValveResourceFormat.App.Viewers;

/// <summary>Parameters of a material below one title.</summary>
/// <param name="Title">Title in capitals, or null for the first parameters, which have none.</param>
/// <param name="Parameters">Parameters from top to bottom.</param>
internal sealed record MaterialSection(string? Title, MaterialParameter[] Parameters);
