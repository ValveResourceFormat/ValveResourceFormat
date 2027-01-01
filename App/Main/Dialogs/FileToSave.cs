using ValveResourceFormat.App.Platform;

namespace ValveResourceFormat.App.Main;

/// <summary>Answer of <see cref="AppFileDialogs.SaveFile"/>.</summary>
/// <param name="Path">Full path, which ends in the extension of the type.</param>
/// <param name="Type">Type of the file, which a typed extension decides before the choice in the dialog.</param>
internal readonly record struct FileToSave(string Path, FileType Type);
