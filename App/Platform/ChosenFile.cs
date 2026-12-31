namespace ValveResourceFormat.App.Platform;

/// <summary>Choice in the native dialog to save a file.</summary>
/// <param name="Path">Full path with the name as the user typed it.</param>
/// <param name="TypeIndex">Index of the chosen <see cref="FileType"/>, or null when the system doesn't tell.</param>
internal readonly record struct ChosenFile(string Path, int? TypeIndex);
