using System.Collections.Frozen;
using ValveResourceFormat.Renderer.Materials;

namespace ValveResourceFormat.App.Viewers;

/// <summary>Render modes that a viewer offers, with headers between them. Never changes, so any thread can read the list.</summary>
internal sealed class RenderModeList
{
    /// <summary>Name of the first mode, which every viewer offers.</summary>
    public const string Default = "Default";

    /// <summary>Name of the mode that shows the reflections of the cube maps.</summary>
    public const string Cubemaps = "Cubemaps";

    /// <summary>Names of all modes and headers. A header can have the name of a mode.</summary>
    public IReadOnlyList<string> Names { get; }

    /// <summary>Indices of the headers in <see cref="Names"/>.</summary>
    public IReadOnlySet<int> Headers { get; }

    /// <param name="supportedModes">Names of the modes that the shaders of the viewer support.</param>
    public RenderModeList(IReadOnlySet<string> supportedModes)
    {
        var names = new List<string>();
        var headers = new List<int>();
        string? nextHeader = null;

        foreach (var item in RenderModes.Items)
        {
            if (item.IsHeader)
            {
                nextHeader = item.Name;
                continue;
            }

            if (item.Name != Default && !supportedModes.Contains(item.Name))
            {
                continue;
            }

            if (nextHeader != null)
            {
                headers.Add(names.Count);
                names.Add(nextHeader);
                nextHeader = null;
            }

            names.Add(item.Name);
        }

        Names = names;
        Headers = headers.ToFrozenSet();
    }

    /// <summary>Gets the index of a mode in <see cref="Names"/>, or -1 when the viewer doesn't offer it.</summary>
    public int IndexOf(string mode)
    {
        for (var i = 0; i < Names.Count; i++)
        {
            if (Names[i] == mode && !Headers.Contains(i))
            {
                return i;
            }
        }

        return -1;
    }
}
