using ValveResourceFormat.ResourceTypes.Choreo;

namespace ValveResourceFormat.App.FileTypes;

/// <summary>Row in the table of a <see cref="ChoreoView"/>.</summary>
/// <param name="name">Name in the first column.</param>
/// <param name="version">Version of the scene or of the list.</param>
/// <param name="scene">Scene of the row, or null for the list itself.</param>
internal sealed class ChoreoItem(string name, int version, ChoreoScene? scene)
{
    public string Name { get; } = name;

    public int Version { get; } = version;

    public ChoreoScene? Scene { get; } = scene;
}
