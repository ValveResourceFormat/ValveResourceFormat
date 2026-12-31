namespace ValveResourceFormat.App.Platform;

/// <summary>Type of files that a file dialog can show.</summary>
/// <param name="Name">Text in the list of types.</param>
/// <param name="Extensions">Extensions without the dot, separated by semicolons, or "*" for all files, see <see cref="AllFiles"/>.</param>
internal readonly record struct FileType(string Name, string Extensions)
{
    /// <summary>Value of <see cref="Extensions"/> for all files.</summary>
    public const string AllFiles = "*";

    /// <summary>Type that shows all files.</summary>
    public static FileType All { get; } = new("All files (*.*)", AllFiles);
}
