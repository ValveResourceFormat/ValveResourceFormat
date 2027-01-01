using ValveResourceFormat.App.Main;

namespace ValveResourceFormat.App.Viewers;

/// <summary>File that the user opens from a 3D view.</summary>
/// <param name="Path">Path without <c>_c</c> at the end.</param>
/// <param name="Start">Camera and state for the new view, or null.</param>
internal readonly record struct FileToOpen(string Path, ViewerStart? Start);
