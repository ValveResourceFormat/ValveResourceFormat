namespace ValveResourceFormat.App.Platform;

/// <summary>Files or text that the user drags over a window or drops there.</summary>
/// <param name="Paths">Full paths of files and folders, or the lines of a text.</param>
/// <param name="IsText">Whether <paramref name="Paths"/> are the lines of a text, which can be anything.</param>
internal sealed record DraggedPaths(IReadOnlyList<string> Paths, bool IsText);
