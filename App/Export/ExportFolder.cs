using System.IO;
using System.Linq;
using System.Threading.Tasks;
using ValvePak;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.IO;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.Utils;

namespace ValveResourceFormat.App.Export;

/// <summary>Exports several files of a package below a folder that the user picks. Each file keeps its whole path.</summary>
internal static class ExportFolder
{
    private const string WorldExtension = "vwrld_c";

    /// <summary>
    /// Order of the types when decompiling, with all others at the end.
    /// A map or model comes before the materials and textures that it brings along, which are skipped later.
    /// </summary>
    private static readonly string[] TypeOrder =
    [
        "vmap_c",
        WorldExtension,
        "vwnod_c",
        "vmdl_c",
        "vmesh_c",
        "vagrp_c",
        "vanim_c",
        "vseq_c",
        "vmorf_c",
        "vmat_c",
        "vtex_c",
    ];

    /// <summary>Asks for the types and the folder, and starts the task that writes the files.</summary>
    /// <param name="tab">Tab of the package, which shows the dialogs. Closing the tab before the user has picked a folder ends the export.</param>
    /// <param name="files">Files of the package, which are listed in the background.</param>
    /// <param name="decompile">Whether to decompile the files, instead of copying them.</param>
    public static void Start(Tab tab, IEnumerable<PackageEntry> files, bool decompile)
        => tab.Jobs.Start("Export files", job => ExportAsync(tab.App, job, tab.Context!, files, decompile));

    private static async Task ExportAsync(Application app, Job job, VrfGuiContext packageContext, IEnumerable<PackageEntry> files, bool decompile)
    {
        var window = app.Windows[0].Content;
        var entries = await job.Run(files.ToArray);

        if (entries.Length == 0)
        {
            await new MessageDialog(MessageIcon.Warning, "Failed to extract", "There are no files to extract.").Ask(window, job);
            return;
        }

        OutputType[]? types = null;

        if (decompile)
        {
            types = await job.Run(() => FindOutputTypes(entries));

            if (await new OutputTypesDialog(types).Ask(window, job) == null)
            {
                return;
            }
        }

        if (await AppFileDialogs.PickOutputFolder(app, job, "Choose which folder to extract files to") is { } folder)
        {
            StartTask(app, packageContext, entries, types, folder);
        }
    }

    /// <summary>Starts the task that writes the files, and lists it above the bottom panel.</summary>
    /// <param name="app">App that runs the task.</param>
    /// <param name="packageContext">Context of the package.</param>
    /// <param name="entries">Files of the package.</param>
    /// <param name="types">Result of <see cref="FindOutputTypes"/> for the same files, or null to copy them.</param>
    /// <param name="folder">Folder that everything is written below.</param>
    internal static void StartTask(Application app, VrfGuiContext packageContext, PackageEntry[] entries, OutputType[]? types, string folder)
    {
        var packageLink = packageContext.GetVpkLink();
        var outputs = types?.ToDictionary(static type => type.Extension, static type => type.Output);

        app.StartTask("Extracting files…", folder, packageContext, async (task, job) =>
        {
            Log.Info(nameof(PackageExporter), $"Folder export started to \"{folder}\"");

            // In the order of the package within each type, which reads faster
            var files = entries
                .OrderBy(entry => outputs == null ? 0 : GetOrder(entry.TypeName))
                .ThenBy(static entry => entry.ArchiveIndex)
                .ThenBy(static entry => entry.Offset)
                .Select(CreateFile);

            await new PackageExporter(task, folder, isFlat: false).RunAsync(files, entries.Length);
        });

        // Returns null for a type that is not exported
        FileToExport? CreateFile(PackageEntry entry)
        {
            var (path, extension) = packageContext.GetPathAndType(entry);
            var outputPath = Path.Join(folder, path);
            var format = ExportFormat.AsIs;

            // A rename in an editor can give the file a type that had no choice
            if (outputs != null && outputs.TryGetValue(extension, out var output))
            {
                if (output == null)
                {
                    return null;
                }

                format = GetFormat(extension, output);

                // The type of a file without an extension is a space, which the name must not get
                if (output != extension)
                {
                    outputPath = Path.ChangeExtension(outputPath, output);
                }
            }

            return new FileToExport(path, VpkLink.Append(packageLink, path), entry, format, outputPath);
        }
    }

    private static int GetOrder(string extension)
    {
        var index = Array.IndexOf(TypeOrder, extension);
        return index < 0 ? TypeOrder.Length : index;
    }

    private static ExportFormat GetFormat(string extension, string output)
    {
        if (!extension.EndsWith(GameFileLoader.CompiledFileSuffix, StringComparison.Ordinal))
        {
            return ExportFormat.AsIs;
        }

        return output switch
        {
            "gltf" or "glb" => ExportFormat.Gltf,
            "image" or "sound" => ExportFormat.Media,
            _ => ExportFormat.Decompiled,
        };
    }

    /// <summary>Lists the types of the files with their choices, the most frequent type first.</summary>
    internal static OutputType[] FindOutputTypes(IEnumerable<PackageEntry> entries)
    {
        var counts = entries.CountBy(static entry => entry.TypeName).ToArray();
        var hasMap = counts.Any(static type => type.Key == "vmap_c");

        return [.. counts
            .OrderByDescending(static type => type.Value)
            .Select(type => CreateOutputType(type.Key, type.Value, hasMap))];
    }

    private static OutputType CreateOutputType(string extension, int count, bool hasMap)
    {
        var source = GetSourceExtension(extension);
        var isMap = source == "vmap" && extension != WorldExtension;

        string[] choices = source switch
        {
            "vmdl" or "vmesh" or "vmap" or "vwrld" or "vwnod" or "vnmclip" or "vnmskel" => [source, "gltf", "glb"],
            "vtex" => ["image", source],
            "vsnd" => ["sound", source],
            _ => [source],
        };

        // A map brings along what it needs, also the world
        return new OutputType(extension, count, choices, isExported: isMap || !hasMap);
    }

    /// <summary>Gets the extension of the source of a compiled type, or the same one for any other type.</summary>
    private static string GetSourceExtension(string extension)
    {
        if (extension == WorldExtension)
        {
            // Decompiled as the map that contains the world
            return "vmap";
        }

        var type = ResourceTypeExtensions.DetermineByFileExtension($".{extension}");

        if (type != ResourceType.Unknown)
        {
            return FileExtract.GetExtension(type);
        }

        var isCompiled = extension.EndsWith(GameFileLoader.CompiledFileSuffix, StringComparison.OrdinalIgnoreCase);
        return isCompiled ? extension[..^GameFileLoader.CompiledFileSuffix.Length] : extension;
    }
}
