using System.Globalization;
using System.Threading;
using ValveResourceFormat.CompiledShader;

namespace ValveResourceFormat.App.FileTypes;

/// <summary>Row in the tree of a shader. Created in the background, and only <see cref="Unpack"/> changes it afterwards.</summary>
/// <param name="text">Text of the row.</param>
/// <param name="content">
/// <see cref="ShaderCollection"/> of the top row, <see cref="VfxProgramData"/>, <see cref="VfxStaticComboVcsEntry"/> or <see cref="VfxShaderFile"/>.
/// Null for a top row without a text to show.
/// </param>
/// <param name="children">Rows below this one, or none for a static combo that is still packed.</param>
internal sealed class ShaderItem(string text, object? content, ShaderItem[] children)
{
    private readonly Lock UnpackLock = new();

    /// <summary>Content of an unpacked static combo, or null.</summary>
    private volatile VfxStaticComboData? Combo;

    public string Text { get; } = text;

    /// <summary>Full names of the enabled combos, one in each line, or null for none.</summary>
    public string? Tooltip { get; private init; }

    public object? Content { get; } = content;

    public ShaderItem[] Children { get; private set; } = children;

    /// <summary>Whether this is a shader file above the programs, which the opened material uses.</summary>
    public bool IsOfMaterial { get; private init; }

    /// <summary>Whether this is a static combo whose shader files are not known yet.</summary>
    public bool IsPacked => Content is VfxStaticComboVcsEntry && Combo == null;

    /// <summary>Creates a row that names the enabled combos behind an id.</summary>
    /// <param name="id">Id of the static combo or shader file.</param>
    /// <param name="combos">Combos of the program.</param>
    /// <param name="config">Value of each combo.</param>
    /// <param name="content">Value of <see cref="Content"/>.</param>
    /// <param name="isOfMaterial">Value of <see cref="IsOfMaterial"/>.</param>
    public static ShaderItem CreateVariant(string id, VfxCombo[] combos, int[] config, object content, bool isOfMaterial = false)
    {
        var names = new List<string>();
        var shortNames = new List<string>();

        for (var i = 0; i < combos.Length; i++)
        {
            if (config[i] == 0)
            {
                continue;
            }

            var name = combos[i].Name;
            var shortName = ShaderUtilHelpers.ShortenShaderParam(name).ToLowerInvariant();
            var value = config[i] > 1 ? string.Create(CultureInfo.InvariantCulture, $"={config[i]}") : string.Empty;
            names.Add(name + value);
            shortNames.Add(shortName + value);
        }

        var hasNames = names.Count > 0;
        var text = hasNames ? $"{id} ({string.Join(", ", shortNames)})" : id;

        return new ShaderItem(text, content, [])
        {
            Tooltip = hasNames ? string.Join('\n', names) : null,
            IsOfMaterial = isOfMaterial,
        };
    }

    /// <summary>Reads a static combo, and creates the rows of its shader files. Returns the same one from then on. Not on the UI thread.</summary>
    public VfxStaticComboData Unpack()
    {
        // The text and the rows can need the static combo at the same time
        lock (UnpackLock)
        {
            if (Combo != null)
            {
                return Combo;
            }

            var combo = ((VfxStaticComboVcsEntry)Content!).Unserialize();
            Children = CreateFileItems(combo);
            Combo = combo;
            return combo;
        }
    }

    private static ShaderItem[] CreateFileItems(VfxStaticComboData combo)
    {
        var program = combo.ParentProgramData!;
        var dynamicComboIds = new Dictionary<int, long>(combo.ShaderFiles.Length);

        // Several dynamic combos can share a file, and the row names the first one
        foreach (var renderState in combo.DynamicComboRenderStates)
        {
            dynamicComboIds.TryAdd(renderState.ShaderFileId, renderState.DynamicComboId);
        }

        var items = new List<ShaderItem>(combo.ShaderFiles.Length);

        foreach (var file in combo.ShaderFiles)
        {
            // KV3 resources may leave unreferenced shader file slots null
            if (file is null || file.Size == 0)
            {
                continue;
            }

            var id = file.ShaderFileId.ToString("X2", CultureInfo.InvariantCulture);
            var config = program.GetDynamicComboConfig(dynamicComboIds[file.ShaderFileId]);
            items.Add(CreateVariant(id, program.DynamicComboArray, config, file));
        }

        return [.. items];
    }
}
