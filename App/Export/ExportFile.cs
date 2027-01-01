using System.IO;
using System.Linq;
using System.Threading.Tasks;
using ValvePak;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.App.Platform;
using ValveResourceFormat.IO;
using ValveResourceFormat.UI.Base;

namespace ValveResourceFormat.App.Export;

/// <summary>Exports one file to a name that the user picks. Reads the file first, because the content decides the types to choose from.</summary>
internal static class ExportFile
{
    /// <summary>Content of the save dialog for a file.</summary>
    /// <param name="Name">Suggested name, with the extension of the first type.</param>
    /// <param name="Types">Types to choose from.</param>
    /// <param name="Format">Format of the first type. All others are <see cref="ExportFormat.Gltf"/>.</param>
    /// <param name="Content">Content to write in place of that of the file, or null.</param>
    internal sealed record Offer(string Name, FileType[] Types, ExportFormat Format, byte[]? Content = null);

    private static readonly FileType[] AllFiles = [FileType.All];

    private static readonly FileType[] GltfTypes =
    [
        new("glTF", "gltf"),
        new("glTF Binary", "glb"),
    ];

    /// <summary>Exports the file of a tab, also while the tab loads or shows an error. The view goes on with the files that it has loaded.</summary>
    /// <param name="tab">Tab with a context. Closing the tab before the user has picked a name ends the export.</param>
    /// <param name="decompile">Whether to decompile the file, instead of copying it.</param>
    public static void StartTab(Tab tab, bool decompile)
    {
        var file = tab.Context!;

        if (file.Entry != null)
        {
            // The context of the tab can have a package of its own, which is the file
            StartEntry(tab, file.ParentGuiContext!, file.Entry, decompile);
            return;
        }

        // Until the tab has found the file, the context has the link that was opened
        var path = file.FileName;
        var isFound = tab.View != null;

        tab.Jobs.Start("Export file", async job =>
        {
            VrfGuiContext context;

            try
            {
                context = isFound ? new VrfGuiContext(path, null) : await LinkedFile.FindAsync(path, job);
            }
            catch (FileNotFoundException e) when (!job.IsCancelled)
            {
                // The message names the file already
                ErrorReport.ShowError(tab.App, e, tab.Jobs);
                return;
            }

            await ExportAsync(tab, job, context, decompile);
        });
    }

    /// <summary>Exports a file of an open package.</summary>
    /// <param name="tab">Tab whose dialogs show. Closing the tab before the user has picked a name ends the export.</param>
    /// <param name="packageContext">Context of the package, which stays open as long as the tab.</param>
    /// <param name="entry">Entry in the package.</param>
    /// <param name="decompile">Whether to decompile the file, instead of copying it.</param>
    public static void StartEntry(Tab tab, VrfGuiContext packageContext, PackageEntry entry, bool decompile)
        => tab.Jobs.Start("Export file", job => ExportAsync(tab, job, new VrfGuiContext(entry, packageContext), decompile));

    /// <summary>Asks where to save the file, and starts the task that writes it.</summary>
    /// <param name="tab">Tab whose dialogs show.</param>
    /// <param name="job">Job that asks.</param>
    /// <param name="context">Context of the file for this export alone, which the method closes.</param>
    /// <param name="decompile">Whether to decompile the file, instead of copying it.</param>
    private static async Task ExportAsync(Tab tab, Job job, VrfGuiContext context, bool decompile)
    {
        using (context)
        {
            try
            {
                if (await AskAsync(tab.App, job, context, decompile) is { } file)
                {
                    StartTask(tab.App, context, file);
                }
            }
            catch (Exception e) when (!job.IsCancelled)
            {
                // The tab would name the package and not the file. The system names a file on disk already.
                var isNamed = context.Entry == null && e.Message.Contains(context.FileName, StringComparison.Ordinal);
                var path = isNamed ? null : context.DisplayPath;
                ErrorReport.ShowError(tab.App, e, tab.Jobs, path);
            }
        }
    }

    /// <summary>Starts the task that writes a file, and lists it above the bottom panel.</summary>
    /// <param name="app">App that runs the task.</param>
    /// <param name="context">Context of the file, which the caller closes.</param>
    /// <param name="file">File and where to write it.</param>
    /// <param name="createContent">Callback that makes <see cref="FileToExport.Content"/> before the file is created, or null.</param>
    internal static void StartTask(Application app, VrfGuiContext context, FileToExport file, Func<Job, Task<byte[]>>? createContent = null)
        => app.StartTask("Extracting files…", file.OutputPath, context, async (task, job) =>
        {
            var name = Path.GetFileName(file.OutputPath);

            if (IsWrittenByEarlierTask(app, task))
            {
                throw new IOException($"\"{name}\" is still being written by another export. Try again once that has ended.");
            }

            task.Progress.Report($"Extracting {file.Path} to \"{name}\"");

            if (file.Entry == null && file.Format != ExportFormat.AsIs)
            {
                // The context of the task keeps this one open
                await job.RunLong(() => context.MountGameAndSearchPaths(job.Token));
            }

            if (createContent != null)
            {
                file = file with { Content = await createContent(job) };
            }

            var exporter = new PackageExporter(task, Path.GetDirectoryName(file.OutputPath)!, isFlat: true);
            await exporter.RunAsync([file], count: 1);

            if (file.Format == ExportFormat.AsIs && task.Errors.Count == 0)
            {
                Log.Info(nameof(ExportFile), $"Saved \"{name}\"");
            }
        });

    /// <summary>Whether a task that started before this one still writes the same file. Parts of both, such as the buffers of a glTF, would mix.</summary>
    private static bool IsWrittenByEarlierTask(Application app, AppTask task)
    {
        foreach (var earlier in app.Tasks)
        {
            if (earlier == task)
            {
                break;
            }

            if (!earlier.HasEnded && string.Equals(earlier.Path, task.Path, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Asks the questions of an export.</summary>
    /// <returns>File to write, or null when the user cancels or nothing can be written.</returns>
    private static async Task<FileToExport?> AskAsync(Application app, Job job, VrfGuiContext context, bool decompile)
    {
        // The library doesn't get the folder of a file on disk
        var path = context.Entry == null ? Path.GetFileName(context.FileName) : context.FileName;
        Offer? offer;

        await using (var stream = await job.RunLong(() => context.OpenFile()))
        {
            if (decompile && IsMap(path) && !await ConfirmMapAsync(app, job))
            {
                return null;
            }

            offer = await job.RunLong(() => CreateOffer(stream, path, decompile));
        }

        if (offer == null)
        {
            return null;
        }

        if (await AppFileDialogs.SaveFile(app, job, "Choose where to save the file", offer.Name, offer.Types) is not { } chosen)
        {
            return null;
        }

        var format = GltfTypes.Contains(chosen.Type) ? ExportFormat.Gltf : offer.Format;

        return new FileToExport(path, context.DisplayPath, context.Entry, format, chosen.Path, offer.Content);
    }

    private static bool IsMap(string path) => Path.GetExtension(path) == ".vmap_c";

    private static async Task<bool> ConfirmMapAsync(Application app, Job job)
    {
        const string Message =
            """
            Decompiling Source2 maps is a difficult process, as such the output will be messy and imperfect, and will not resemble how real .vmap files are made!

            - Models will be merged by material across the map.
            - Parts of the skybox mesh might be missing.
            - The collision of the map will be merged into one mesh using special materials.
            - The map will lack lightmap resolution volumes.
            - Hammer meshes will be triangulated.

            It is NOT ADVISED to work on decompiled maps as your first map if you are new to mapping!
            """;

        var question = new ConfirmDialog(MessageIcon.Warning, "Decompile warning", Message, "Export", isDestructive: false);
        return await question.Ask(app.Windows[0].Content, job) != null;
    }

    /// <summary>Reads the file to find the types that it can be saved as. Converts a file that is not compiled already here.</summary>
    /// <param name="stream">Content of the file.</param>
    /// <param name="path">Path of the file, of which the dialog gets only the name.</param>
    /// <param name="decompile">Whether to offer another format than that of the file.</param>
    /// <returns>Types and the suggested name, or null for a file with nothing to write.</returns>
    internal static Offer? CreateOffer(Stream stream, string path, bool decompile)
    {
        if (decompile && path.EndsWith(GameFileLoader.CompiledFileSuffix, StringComparison.Ordinal))
        {
            return CreateResourceOffer(stream, path);
        }

        var name = Path.GetFileName(path);

        if (!decompile || !FileExtract.TryExtractNonResource(stream, path, out var content))
        {
            return new Offer(name, AllFiles, ExportFormat.AsIs);
        }

        using (content)
        {
            if (content.Data == null)
            {
                // Content has no data to extract, only potentially subfiles
                Log.Info(nameof(ExportFile), $"File \"{path}\" has no extractable data");
                return null;
            }

            name = Path.ChangeExtension(name, Path.GetExtension(content.FileName));
            return new Offer(name, AllFiles, ExportFormat.AsIs, content.Data);
        }
    }

    private static Offer CreateResourceOffer(Stream stream, string path)
    {
        using var resource = new Resource
        {
            FileName = path,
        };

        resource.Read(stream);

        if (resource.ResourceType == ResourceType.Texture && new TextureExtract(resource).GetFirstImageFileName() is { } imageName)
        {
            var imageExtension = Path.GetExtension(imageName)[1..];
            return new Offer(imageName, [new($"{imageExtension} file", imageExtension)], ExportFormat.Decompiled);
        }

        var extension = FileExtract.GetExtension(resource);
        FileType[] types = [new($"{extension} file", extension)];

        if (GltfModelExporter.CanExport(resource))
        {
            types = [.. types, .. GltfTypes];
        }

        var name = Path.GetFileNameWithoutExtension(path);

        if (IsMap(path))
        {
            // Users compile the map again, and de_dust2 would replace the one of the game
            name += "_d";
        }

        return new Offer($"{name}.{extension}", types, ExportFormat.Decompiled);
    }
}
