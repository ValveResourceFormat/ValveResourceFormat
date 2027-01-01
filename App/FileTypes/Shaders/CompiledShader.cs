using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.CompiledShader;
using ValveResourceFormat.IO;
using ValveResourceFormat.ResourceTypes;
using ValveResourceFormat.Utils;

namespace ValveResourceFormat.App.FileTypes;

/// <summary>Whole shader that a file or a material belongs to, with all programs. The loading class disposes it, not the view.</summary>
/// <param name="shaders">Files of the shader, which stay open, because static combos are read when they first show.</param>
internal sealed class CompiledShader(ShaderCollection shaders) : IViewer
{
    /// <summary>Top row of the tree, with the programs below.</summary>
    public required ShaderItem Root { get; init; }

    /// <summary>Programs or static combos whose rows are open at the start.</summary>
    public required ShaderItem[] OpenItems { get; init; }

    public static bool IsAccepted(uint magic)
    {
        return magic == VfxProgramData.MAGIC;
    }

    /// <summary>Reads all files of the shader, from the package of the opened file or from its folder.</summary>
    /// <param name="vrfGuiContext">Context of the opened file.</param>
    /// <param name="cancellationToken">Token that stops the load.</param>
    public static CompiledShader Load(VrfGuiContext vrfGuiContext, CancellationToken cancellationToken)
    {
        var fileName = Path.GetFileName(vrfGuiContext.FileName);
        var programType = ShaderUtilHelpers.ComputeVCSFileName(fileName).ProgramType;

        // CurrentPackage is also set for a file on disk that was opened from a package
        var package = vrfGuiContext.Entry == null ? null : vrfGuiContext.ParentGuiContext!.CurrentPackage;
        var files = package == null ? null : vrfGuiContext.GetEntries(package, "vcs");
        var shaders = ShaderCollection.GetShaderCollection(vrfGuiContext.FileName, package, files);

        try
        {
            var name = fileName[..fileName.LastIndexOf('_', StringComparison.Ordinal)];
            return Create(shaders, name, programType, cancellationToken);
        }
        catch
        {
            shaders.Dispose();
            throw;
        }
    }

    /// <summary>Creates the rows of the tree.</summary>
    /// <param name="shaders">Files of the shader.</param>
    /// <param name="name">Common part of the file names, with the platform and the shader model.</param>
    /// <param name="programType">Program whose file was opened.</param>
    /// <param name="cancellationToken">Token that is checked for each program.</param>
    private static CompiledShader Create(ShaderCollection shaders, string name, VcsProgramType programType, CancellationToken cancellationToken)
    {
        var programs = new List<ShaderItem>();

        foreach (var program in shaders.OrderBy(static program => program.VcsProgramType))
        {
            cancellationToken.ThrowIfCancellationRequested();

            programs.Add(CreateProgramItem(program, name));
        }

        // ShaderExtract needs the features file
        var content = shaders.Features == null ? null : shaders;

        return new CompiledShader(shaders)
        {
            Root = new ShaderItem($"{name}.vfx", content, [.. programs]),
            OpenItems = [.. programs.Where(item => ((VfxProgramData)item.Content!).VcsProgramType == programType)],
        };
    }

    /// <summary>Creates the rows for a material. The used static combos are unpacked, with the first shader file of each above the programs.</summary>
    /// <param name="shaders">Files of the shader, which another class disposes after the view.</param>
    /// <param name="material">Material whose features choose the static combos.</param>
    /// <param name="cancellationToken">Token that is checked for each program.</param>
    public static CompiledShader CreateForMaterial(ShaderCollection shaders, Material material, CancellationToken cancellationToken)
    {
        var name = Path.GetFileNameWithoutExtension(material.ShaderName);
        var features = ShaderDataProvider.GetMaterialFeatureState(material);
        var programs = new List<ShaderItem>();
        var usedFiles = new List<ShaderItem>();
        var usedCombos = new List<ShaderItem>();

        foreach (var program in shaders.OrderBy(static program => program.VcsProgramType))
        {
            cancellationToken.ThrowIfCancellationRequested();

            var item = CreateProgramItem(program, name);
            programs.Add(item);

            if (program.StaticComboEntries.Count == 0)
            {
                continue;
            }

            var (config, comboId) = ShaderDataProvider.ResolveStaticConfiguration(shaders.Features!, program, features);

            if (Array.Find(item.Children, child => ((VfxStaticComboVcsEntry)child.Content!).StaticComboId == comboId) is not { } comboItem)
            {
                continue;
            }

            var combo = comboItem.Unpack();
            usedCombos.Add(comboItem);

            if (combo.ShaderFiles is [{ Bytecode.Length: > 0 } file, ..])
            {
                usedFiles.Add(ShaderItem.CreateVariant($"Material {program.VcsProgramType}", program.StaticComboArray, config, file, isOfMaterial: true));
            }
        }

        return new CompiledShader(shaders)
        {
            Root = new ShaderItem($"{name}.vfx", shaders, [.. usedFiles, .. programs]),
            OpenItems = [.. usedCombos],
        };
    }

    private static ShaderItem CreateProgramItem(VfxProgramData program, string shaderName)
    {
        var fileName = program.FilenamePath!;

        // The full path of a file that is not in a package stays whole
        if (fileName.StartsWith(shaderName, StringComparison.Ordinal))
        {
            fileName = fileName[(shaderName.Length + 1)..];
        }

        if (program.StaticComboEntries.Count == 0)
        {
            // A features file can have more states than ComboConfigMapping can count
            return new ShaderItem(fileName, program, []);
        }

        var configs = new ComboConfigMapping(program);
        var combos = new List<ShaderItem>(program.StaticComboEntries.Count);

        foreach (var (comboId, entry) in program.StaticComboEntries)
        {
            var id = comboId.ToString("x08", CultureInfo.InvariantCulture);
            combos.Add(ShaderItem.CreateVariant(id, program.StaticComboArray, configs.GetConfigState(comboId), entry));
        }

        return new ShaderItem(fileName, program, [.. combos]);
    }

    public View CreateView(Tab tab) => new ShaderView(tab, this);

    /// <summary>Creates the text of a row with <see cref="ShaderItem.Content"/>. Not on the UI thread.</summary>
    /// <param name="item">Row of the tree.</param>
    /// <param name="cancellationToken">Token that stops the text of a whole shader.</param>
    public string CreateText(ShaderItem item, CancellationToken cancellationToken)
    {
        switch (item.Content)
        {
            case VfxShaderFile file:
                return file.GetDecompiledFile();

            case VfxStaticComboVcsEntry:
            {
                using var output = new IndentedTextWriter();
                _ = new PrintStaticComboSummary(item.Unpack(), output);
                return output.ToString();
            }

            case VfxProgramData program:
            {
                using var output = new IndentedTextWriter();
                program.PrintSummary(output, shaders.Features);
                return output.ToString();
            }

            default:
                // A new one for each text, because a cancelled text can still use the last one
                return new ShaderExtract(shaders).ToVFX(cancellationToken);
        }
    }

    public ValueTask DisposeAsync()
    {
        shaders.Dispose();
        return ValueTask.CompletedTask;
    }
}
