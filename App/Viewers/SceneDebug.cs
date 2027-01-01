using System.Linq;
using ValveResourceFormat.App.Drawing;
using ValveResourceFormat.Renderer;
using ValveResourceFormat.Renderer.Editor.ToolRender;
using ValveResourceFormat.Renderer.Input;
using ValveResourceFormat.Renderer.SceneEnvironment;
using ValveResourceFormat.Utils;

namespace ValveResourceFormat.App.Viewers;

/// <summary>Values of the group "Debug" in the sidebar of a 3D view, with the visibility lines and physics traces. All methods are for the viewer thread.</summary>
internal sealed class SceneDebug
{
    /// <summary>Font size in pixels at 100% scale of the lines about the visibility.</summary>
    private const float TextScale = 14f;

    /// <summary>Names of <see cref="LightProbeDebugGridMode"/>, in the same order.</summary>
    public static readonly string[] LightProbeGrids = ["Off", "Closest", "Closest and keep", "All"];

    /// <summary>Names for <see cref="LightProbeSurface"/>.</summary>
    public static readonly string[] LightProbeSurfaces = ["Diffuse", "Mirror"];

    /// <summary>Names of <see cref="EnvMapDebugColorsMode"/>, in the same order.</summary>
    public static readonly string[] CubemapColorModes = ["Off", "Reflections and markers", "Markers only"];

    private readonly Renderer.Renderer Renderer;
    private readonly SceneRenderModes RenderModes;

    private readonly TextRenderer.TextBuffer ClusterText = new("PVS cluster 1000000000");
    private readonly TextRenderer.TextBuffer VisibleClustersText = new("PVS visible: 1000000000/1000000000 clusters");

    private bool IsCullingLocked;
    private LightProbeDebugGridMode LightProbeGridMode;
    private bool HasMirrorSurface;
    private EnvMapDebugColorsMode CubemapColorsMode;
    private bool DrawsVisibility;
    private bool DrawsPhysicsTraces;

    /// <summary>Whether culling keeps the frustum and position that the camera had when this was turned on.</summary>
    public ViewerValue<bool> LocksCulling { get; }

    /// <summary>Index in <see cref="LightProbeGrids"/>.</summary>
    public ViewerValue<int> LightProbeGrid { get; }

    /// <summary>Index in <see cref="LightProbeSurfaces"/>, for the spheres of <see cref="LightProbeGrid"/>.</summary>
    public ViewerValue<int> LightProbeSurface { get; }

    /// <summary>Index in <see cref="CubemapColorModes"/>, which counts only in the render mode <see cref="RenderModeList.Cubemaps"/>.</summary>
    public ViewerValue<int> CubemapColors { get; }

    public ViewerValue<bool> ShowsOccludedBounds { get; }

    /// <summary>Whether to show the PVS cluster of the camera and the number of visible clusters.</summary>
    public ViewerValue<bool> ShowsVisibility { get; }

    /// <summary>Whether to draw a physics trace from the camera, with a box at the end.</summary>
    public ViewerValue<bool> ShowsPhysicsTraces { get; }

    /// <summary>Whether the names of the playing sounds show at their places.</summary>
    public ViewerValue<bool> ShowsSounds { get; }

    /// <summary>Whether entities, particles and animations are computed one after the other.</summary>
    public ViewerValue<bool> IsSimulationSerial { get; }

    /// <summary>Whether a scene has light probe volumes. Set at the end of the load.</summary>
    public bool HasLightProbes { get; private set; }

    /// <summary>Whether a scene has cube maps besides the one of the default light. Set at the end of the load.</summary>
    public bool HasCubemaps { get; private set; }

    /// <summary>Whether the map has visibility data. Set at the end of the load.</summary>
    public bool HasVisibility { get; private set; }

    /// <summary>Whether a trace can hit something. Set at the end of the load.</summary>
    public bool HasPhysics { get; private set; }

    /// <param name="values">Values of the viewer.</param>
    /// <param name="renderer">Renderer with the scenes.</param>
    /// <param name="renderModes">Render modes of the viewer.</param>
    public SceneDebug(ViewerValues values, Renderer.Renderer renderer, SceneRenderModes renderModes)
    {
        Renderer = renderer;
        RenderModes = renderModes;

        LocksCulling = values.Add(() => IsCullingLocked, LockCulling);
        LightProbeGrid = values.Add(() => (int)LightProbeGridMode, index => LightProbeGridMode = (LightProbeDebugGridMode)index);
        LightProbeSurface = values.Add(() => HasMirrorSurface ? 1 : 0, index => HasMirrorSurface = index == 1);
        CubemapColors = values.Add(() => (int)CubemapColorsMode, index => CubemapColorsMode = (EnvMapDebugColorsMode)index);
        ShowsOccludedBounds = values.Add(() => renderer.Settings.OcclusionDebugEnabled, isOn => renderer.Settings.OcclusionDebugEnabled = isOn);
        ShowsVisibility = values.Add(() => DrawsVisibility, isOn => DrawsVisibility = isOn);
        ShowsPhysicsTraces = values.Add(() => DrawsPhysicsTraces, isOn => DrawsPhysicsTraces = isOn);
        ShowsSounds = values.Add(() => renderer.ShowSoundDebug, isOn => renderer.ShowSoundDebug = isOn);
        IsSimulationSerial = values.Add(() => !renderer.ParallelSimulation, isOn => renderer.ParallelSimulation = !isOn);
    }

    /// <summary>Sets the properties about the content of the scenes. Call at the end of the load.</summary>
    public void FindContent()
    {
        HasLightProbes = Renderer.Scenes.Any(static scene => scene.LightingInfo.LightProbes.Count > 0);
        HasCubemaps = Renderer.Scenes.Any(static scene => scene.LightingInfo.EnvMaps.Exists(static envMap => envMap.EntityData != null));
        HasVisibility = Renderer.Scene.VoxelVisibility != null;
        HasPhysics = !Renderer.EntitySystem.PhysicsWorld.IsEmpty;
    }

    private void LockCulling(bool isLocked)
    {
        IsCullingLocked = isLocked;
        Renderer.LockedCullFrustum = isLocked ? Renderer.Camera.ViewFrustum.Clone() : null;
        Renderer.LockedCullPosition = isLocked ? Renderer.Camera.Location : null;
    }

    /// <summary>Applies the choices for the lighting to all scenes, because the logic of a map can load more. Call before each frame.</summary>
    public void UpdateLighting()
    {
        var cubemapColors = RenderModes.IsCubemaps ? CubemapColorsMode : EnvMapDebugColorsMode.Off;
        var scenes = Renderer.Scenes;

        for (var i = 0; i < scenes.Count; i++)
        {
            var lighting = scenes[i].LightingDebug;
            lighting.EnvMapColors = cubemapColors;
            lighting.LightProbeGrid = LightProbeGridMode;

            if (HasMirrorSurface)
            {
                lighting.LightProbeGridAlbedo = Color32.White;
                lighting.LightProbeGridRoughness = 0f;
                lighting.LightProbeGridMetalness = 1f;
            }
            else
            {
                lighting.LightProbeGridAlbedo = new Color32(128, 128, 128);
                lighting.LightProbeGridRoughness = 0.5f;
                lighting.LightProbeGridMetalness = 0f;
            }
        }
    }

    /// <summary>Adds the lines of <see cref="ShowsPhysicsTraces"/>.</summary>
    public void DrawShapes(ToolRenderContext context, UserInput input)
    {
        if (DrawsPhysicsTraces)
        {
            PhysicsTraceDebugRenderer.Draw(context, Renderer.EntitySystem.PhysicsWorld, input, Renderer.Camera);
        }
    }

    /// <summary>Adds the lines of <see cref="ShowsVisibility"/>.</summary>
    /// <param name="textRenderer">Renderer that draws the texts.</param>
    /// <param name="top">Baseline of the first line in pixels.</param>
    public void DrawTexts(TextRenderer textRenderer, float top)
    {
        if (!DrawsVisibility || Renderer.Scene.VoxelVisibility is not { } visibility)
        {
            return;
        }

        var position = Renderer.LockedCullPosition ?? Renderer.Camera.Location;
        var cluster = visibility.GetClusterForPosition(position);

        if (cluster < 0)
        {
            DrawLine(textRenderer, top, "No PVS at this position", new Color32(255, 0, 0));
        }
        else
        {
            DrawLine(textRenderer, top, ClusterText.Format($"PVS cluster {cluster}"), Color32.White);
        }

        var visibleClusters = Renderer.MainViewState?.Pvs ?? default;

        if (visibleClusters.IsEmpty)
        {
            return;
        }

        var count = 0;

        foreach (var bits in visibleClusters.Span)
        {
            count += BitOperations.PopCount(bits);
        }

        var text = VisibleClustersText.Format($"PVS visible: {count}/{visibility.ClusterCount} clusters");
        DrawLine(textRenderer, top + 16f * textRenderer.DisplayScale, text, Color32.White);
    }

    private static void DrawLine(TextRenderer textRenderer, float y, TextRenderer.TextMemory text, Color32 color) => textRenderer.AddText(new TextRenderer.TextRenderRequest
    {
        X = 4f * textRenderer.DisplayScale,
        Y = y,
        Scale = TextScale,
        Color = color,
        Text = text,
    });
}
