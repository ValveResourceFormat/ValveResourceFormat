namespace ValveResourceFormat.App.Platform;

/// <summary>Type of files that a file dialog can show.</summary>
/// <param name="Name">Text in the list of types.</param>
/// <param name="Extensions">Extensions without the dot, separated by semicolons, or "*" for all files.</param>
internal readonly record struct FileType(string Name, string Extensions);
