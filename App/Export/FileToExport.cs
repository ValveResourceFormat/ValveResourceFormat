using ValvePak;
using ValveResourceFormat.App.Files;

namespace ValveResourceFormat.App.Export;

/// <summary>File for a <see cref="PackageExporter"/>.</summary>
/// <param name="Path">Path in the package, or only the name of a file on disk.</param>
/// <param name="DisplayPath">Value of <see cref="VrfGuiContext.DisplayPath"/>, for the report of an error.</param>
/// <param name="Entry">Entry in the package, or null for a file on disk.</param>
/// <param name="Format">Format of the written file.</param>
/// <param name="OutputPath">Full path of the written file. <see cref="ExportFormat.Media"/> replaces the extension.</param>
/// <param name="Content">Content to write in place of that of the file, or null.</param>
internal sealed record FileToExport(string Path, string DisplayPath, PackageEntry? Entry, ExportFormat Format, string OutputPath, byte[]? Content = null);
