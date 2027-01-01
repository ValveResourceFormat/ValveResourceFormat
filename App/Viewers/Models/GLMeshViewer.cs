using ValveResourceFormat.App.Drawing;
using ValveResourceFormat.Renderer.SceneNodes;
using ValveResourceFormat.ResourceTypes;

namespace ValveResourceFormat.App.Viewers;

/// <summary>Viewer for a mesh file, which models of older games have.</summary>
/// <param name="setup">Objects of the app that the viewer needs.</param>
/// <param name="mesh">Mesh, whose file stays open until the viewer has ended.</param>
internal sealed class GLMeshViewer(ViewerSetup setup, Mesh mesh) : GLSingleNodeViewer(setup)
{
    protected override void LoadScene() => Scene.Add(new MeshSceneNode(Scene, mesh, meshIndex: 0), dynamic: false);
}
