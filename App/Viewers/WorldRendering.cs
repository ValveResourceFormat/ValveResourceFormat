using System.Linq;
using ValveResourceFormat.App.Drawing;
using ValveResourceFormat.Renderer;

namespace ValveResourceFormat.App.Viewers;

/// <summary>Values of the group "World" in the sidebar of a map: effects, culling and the exposure.</summary>
internal sealed class WorldRendering
{
    private readonly Renderer.Renderer Renderer;

    public ViewerValue<bool> ShowsSkybox { get; }

    public ViewerValue<bool> ShowsFog { get; }

    public ViewerValue<bool> ShowsVolumetricFog { get; }

    public ViewerValue<bool> UsesColorCorrection { get; }

    public ViewerValue<bool> UsesVisibilityCulling { get; }

    public ViewerValue<bool> UsesVisibilityBoxes { get; }

    /// <summary>Whether the GPU culls objects. Starts off with <see cref="GLEnvironment.SlowMultiDrawIndirect"/>.</summary>
    public ViewerValue<bool> UsesGpuCulling { get; }

    /// <summary>Whether objects behind others are left out. Only with <see cref="UsesGpuCulling"/>.</summary>
    public ViewerValue<bool> UsesOcclusionCulling { get; }

    public ViewerValue<bool> UsesDepthPrepass { get; }

    public ViewerValue<bool> UsesAmbientOcclusion { get; }

    public ViewerValue<bool> UsesBarnLights { get; }

    public ViewerValue<bool> UsesTiledLightCulling { get; }

    /// <summary>Exposure of the last frame, or the fixed one after the first press on the slider.</summary>
    public ViewerValue<float> Exposure { get; }

    /// <summary>Whether the map has a 3D skybox. Set at the end of the load.</summary>
    public bool HasSkybox { get; private set; }

    /// <summary>Whether a scene has visibility boxes. Set at the end of the load.</summary>
    public bool HasVisibilityBoxes { get; private set; }

    /// <param name="values">Values of the viewer.</param>
    /// <param name="renderer">Renderer with the scenes of the map.</param>
    public WorldRendering(ViewerValues values, Renderer.Renderer renderer)
    {
        Renderer = renderer;
        var postprocess = renderer.Postprocess;

        // Settings is a struct, so a local would be a copy
        ShowsSkybox = values.Add(() => renderer.Settings.ShowSkybox, isOn => renderer.Settings.ShowSkybox = isOn);
        ShowsFog = values.Add(() => renderer.Settings.FogEnabled, isOn => renderer.Settings.FogEnabled = isOn);
        ShowsVolumetricFog = values.Add(() => renderer.Settings.VolumetricFogEnabled, isOn => renderer.Settings.VolumetricFogEnabled = isOn);
        UsesColorCorrection = values.Add(() => postprocess.ColorCorrectionEnabled, isOn => postprocess.ColorCorrectionEnabled = isOn);
        UsesVisibilityCulling = values.Add(() => renderer.Settings.EnablePvsCulling, isOn => renderer.Settings.EnablePvsCulling = isOn);
        UsesVisibilityBoxes = values.Add(() => renderer.Settings.EnableVisBoxCulling, isOn => renderer.Settings.EnableVisBoxCulling = isOn);
        UsesGpuCulling = values.Add(() => renderer.Settings.EnableIndirectDraws, isOn => renderer.Settings.EnableIndirectDraws = isOn);
        UsesOcclusionCulling = values.Add(() => renderer.Settings.EnableOcclusionCulling, isOn => renderer.Settings.EnableOcclusionCulling = isOn);
        UsesDepthPrepass = values.Add(() => renderer.Settings.EnableDepthPrepass, isOn => renderer.Settings.EnableDepthPrepass = isOn);
        UsesAmbientOcclusion = values.Add(() => renderer.Settings.EnableScreenSpaceAo, isOn => renderer.Settings.EnableScreenSpaceAo = isOn);
        UsesBarnLights = values.Add(() => renderer.Settings.EnableBarnLights, isOn => renderer.Settings.EnableBarnLights = isOn);
        UsesTiledLightCulling = values.Add(() => renderer.Settings.EnableTiledLightCulling, isOn => renderer.Settings.EnableTiledLightCulling = isOn);
        Exposure = values.Add(GetExposure, exposure => postprocess.CustomExposure = exposure, HoldExposure);
    }

    /// <summary>Sets the properties about the content of the map. Call at the end of the load, on the viewer thread.</summary>
    public void FindContent()
    {
        HasSkybox = Renderer.HasSky;
        HasVisibilityBoxes = Renderer.Scenes.Any(static scene => scene.VisibilityBoxes.Count > 0);
    }

    private float GetExposure()
    {
        var postprocess = Renderer.Postprocess;

        if (postprocess.CustomExposure != -1)
        {
            return postprocess.CustomExposure;
        }

        // As many decimal places as the label, or the sidebar would change in each frame
        return MathF.Round(postprocess.TonemapScalar, 2);
    }

    /// <summary>Fixes the exposure at the start of a drag, also when the slider then stays where it is.</summary>
    private void HoldExposure(bool isHeld)
    {
        if (isHeld)
        {
            Renderer.Postprocess.CustomExposure = GetExposure();
        }
    }
}
