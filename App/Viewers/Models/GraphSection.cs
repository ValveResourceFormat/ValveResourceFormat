namespace ValveResourceFormat.App.Viewers;

/// <summary>Parameters of an animation graph below one title.</summary>
/// <param name="Title">Title in capitals.</param>
/// <param name="Parameters">Parameters from top to bottom, at least one.</param>
internal sealed record GraphSection(string Title, GraphParameter[] Parameters);
