namespace ValveResourceFormat.App.Main;

/// <summary>Files with the same extension in an <see cref="OutputTypesDialog"/>, with the extension that they get in an export.</summary>
/// <param name="extension">Extension without a dot, as stored in the package.</param>
/// <param name="count">Number of files.</param>
/// <param name="choices">Extensions to choose from.</param>
/// <param name="isExported">Whether the first of the choices is chosen at the start. Otherwise the files are not exported.</param>
internal sealed class OutputType(string extension, int count, string[] choices, bool isExported)
{
    /// <summary>Texts to choose from, of which the first one exports nothing.</summary>
    public string[] Items { get; } = ["* Do not export *", .. choices];

    /// <summary>Index of the chosen text in <see cref="Items"/>.</summary>
    public int Selected { get; set; } = isExported ? 1 : 0;

    public string Extension => extension;

    public string CountText { get; } = count == 1 ? "1 file" : $"{count} files";

    /// <summary>Chosen extension, or null for files that are not exported.</summary>
    public string? Output => Selected == 0 ? null : Items[Selected];
}
