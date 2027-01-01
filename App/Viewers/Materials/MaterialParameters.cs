using System.Linq;
using ValveResourceFormat.App.Drawing;
using ValveResourceFormat.CompiledShader;
using ValveResourceFormat.Renderer.Materials;

namespace ValveResourceFormat.App.Viewers;

/// <summary>
/// Parameters of a material for the sidebar. A change goes to all materials that draw the objects, and never to the file.
/// All methods are for the viewer thread.
/// </summary>
internal sealed class MaterialParameters
{
    private readonly ViewerValues Values;

    /// <summary>Material that the rows show.</summary>
    private readonly RenderMaterial Shared;

    /// <summary><see cref="Shared"/> and the copies for the preview model.</summary>
    private readonly RenderMaterial[] Materials;

    /// <summary>Names that the shader of the renderer declares.</summary>
    private readonly HashSet<string> ShaderNames;

    /// <summary>Descriptions of the game for each name, empty without the shader files of the game.</summary>
    private readonly Dictionary<string, VfxVariableDescription> Descriptions = [];

    /// <summary>Sections from top to bottom, empty for a material without parameters.</summary>
    public MaterialSection[] Sections { get; }

    /// <param name="values">Values of the viewer.</param>
    /// <param name="shared">Material that the rows show, never drawn as an overlay.</param>
    /// <param name="copies">Copies for the draw calls of the preview model.</param>
    /// <param name="features">Features file of the game shader, or null when the shader files were not found.</param>
    public MaterialParameters(ViewerValues values, RenderMaterial shared, IEnumerable<RenderMaterial> copies, VfxProgramData? features)
    {
        Values = values;
        Shared = shared;
        Materials = [shared, .. copies];

        ShaderNames = GetNames(shared.Shader.Default);

        foreach (var description in features?.VariableDescriptions ?? [])
        {
            Descriptions[description.Name] = description;
        }

        Sections = CreateSections();
    }

    private MaterialSection[] CreateSections()
    {
        var names = Sort(FindNames(), name => GetDescription(name)?.UiGroup);
        var sections = names.GroupBy(GetTitle);
        return [.. sections.Select(section => new MaterialSection(section.Key, [.. section.Select(CreateParameter)]))];
    }

    private VfxVariableDescription? GetDescription(string name) => Descriptions.GetValueOrDefault(name);

    /// <summary>Gets the title above a parameter, or null for one without a description or a heading.</summary>
    private string? GetTitle(string name)
    {
        var heading = GetDescription(name)?.UiGroup.Heading;
        return string.IsNullOrEmpty(heading) ? null : heading.ToUpperInvariant();
    }

    /// <summary>Finds the parameters of the material, and those of the shader that the game has too.</summary>
    private HashSet<string> FindNames()
    {
        var names = GetNames(Shared);

        foreach (var name in ShaderNames)
        {
            if (Descriptions.Count == 0 || Descriptions.ContainsKey(name))
            {
                names.Add(name);
            }
        }

        return names;
    }

    private static HashSet<string> GetNames(RenderMaterial material)
        => [.. material.FloatParams.Keys, .. material.IntParams.Keys, .. material.VectorParams.Keys];

    /// <summary>Sorts names by heading, group and variable order. Names without a description come first, then those without a heading.</summary>
    /// <param name="names">Names in the shader.</param>
    /// <param name="getGroup">Function that gets the group of a name, or null without a description.</param>
    public static IEnumerable<string> Sort(IEnumerable<string> names, Func<string, UiGroup?> getGroup) => names
        .OrderBy(name => getGroup(name)?.Heading, StringComparer.InvariantCulture)
        .ThenBy(name => getGroup(name)?.HeadingOrder)
        .ThenBy(name => getGroup(name)?.Group, StringComparer.InvariantCulture)
        .ThenBy(name => getGroup(name)?.GroupOrder)
        .ThenBy(name => getGroup(name)?.VariableOrder)
        .ThenBy(static name => name, StringComparer.InvariantCulture);

    private MaterialParameter CreateParameter(string name)
    {
        var defaults = Shared.Shader.Default;
        var description = GetDescription(name);
        var displayName = MaterialParameter.GetDisplayName(name);
        var isEnabled = ShaderNames.Contains(name);

        if (Shared.FloatParams.ContainsKey(name) || defaults.FloatParams.ContainsKey(name))
        {
            var (min, max) = description == null ? (0f, 1f) : MaterialParameter.GetSliderRange(description.FloatMins[0], description.FloatMaxs[0]);
            var value = Values.Add(() => Read(Shared.FloatParams, defaults.FloatParams, name), value => SetNumber(name, value));
            return new MaterialParameter.Number(displayName, isEnabled, value, min, max);
        }

        if (Shared.IntParams.ContainsKey(name) || defaults.IntParams.ContainsKey(name))
        {
            return CreateInteger(name, displayName, isEnabled, description);
        }

        var vector = Values.Add(() => Read(Shared.VectorParams, defaults.VectorParams, name), value => SetVector(name, value));

        if (description?.UiType == UiType.Color)
        {
            return new MaterialParameter.Tint(displayName, isEnabled, vector);
        }

        return new MaterialParameter.Vector(displayName, isEnabled, vector, Shared.Shader.GetRegisterSize(name));
    }

    private MaterialParameter CreateInteger(string name, string displayName, bool isEnabled, VfxVariableDescription? description)
    {
        var defaults = Shared.Shader.Default.IntParams;
        var number = (int)Read(Shared.IntParams, defaults, name);
        var isFeatureFlag = name.StartsWith("F_", StringComparison.OrdinalIgnoreCase) && number is 0 or 1;

        if (isFeatureFlag || Shared.Shader.IsBooleanParameter(name))
        {
            var isOn = Values.Add(() => Read(Shared.IntParams, defaults, name) != 0, value => SetInteger(name, value ? 1 : 0));
            return new MaterialParameter.Flag(displayName, isEnabled, isOn);
        }

        var min = Math.Min(number, 0);
        var max = Math.Max(number, 1);

        if (description != null && description.IntMins[0] <= description.IntMaxs[0])
        {
            min = description.IntMins[0];
            max = description.IntMaxs[0];
        }

        var value = Values.Add(() => (int)Read(Shared.IntParams, defaults, name), value => SetInteger(name, value));
        return new MaterialParameter.Integer(displayName, isEnabled, value, min, max);
    }

    /// <summary>Reads the value of the material, or else the default of the shader.</summary>
    private static T Read<T>(MaterialInputs<T> own, MaterialInputs<T> defaults, string name)
        => own.TryGetValue(name, out var value) ? value : defaults.GetValueOrDefault(name)!;

    private void SetNumber(string name, float value)
    {
        foreach (var material in Materials)
        {
            material.FloatParams[name] = value;
        }
    }

    private void SetInteger(string name, int value)
    {
        foreach (var material in Materials)
        {
            material.IntParams[name] = value;
            material.LoadRenderState();
        }

        // The render state of a decal sets it again
        Shared.IsOverlay = false;
    }

    private void SetVector(string name, Vector4 value)
    {
        foreach (var material in Materials)
        {
            material.VectorParams[name] = value;
        }
    }
}
