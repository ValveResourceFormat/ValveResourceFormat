using ValveResourceFormat.App.Drawing;
using ValveResourceFormat.Renderer.SceneEnvironment;

namespace ValveResourceFormat.App.Viewers;

/// <summary>Viewer for a material of a sky, which is drawn around the camera.</summary>
/// <param name="setup">Objects of the app that the viewer needs.</param>
/// <param name="file">Material, which stays open until the viewer has ended.</param>
internal sealed class GLSkyboxViewer(ViewerSetup setup, Resource file) : GLSceneViewer(setup)
{
    protected override void LoadScene()
        => Renderer.Skybox2D = new SceneSkybox2D(RendererContext.MaterialLoader.LoadMaterial(file));
}
