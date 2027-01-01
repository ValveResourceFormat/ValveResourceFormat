using System.Threading.Tasks;
using ValveResourceFormat.App.Drawing;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.Renderer;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.Viewers;

/// <summary>View with the picture of a <see cref="GLWorldViewer"/>.</summary>
/// <param name="tab">Tab that owns the view.</param>
/// <param name="viewer">Viewer that draws the picture, not started yet.</param>
/// <param name="onMapLoaded">Callback for the data of a map, not called for a single world node or after an error.</param>
internal sealed class WorldView(Tab tab, GLWorldViewer viewer, Action<LoadedMap>? onMapLoaded = null) : SceneView<GLWorldViewer>(tab, viewer)
{
    private static readonly KeyHint[] Hints =
    [
        new("Q/Z", "Up/Down", AppIcons.Icons["Keys.Q"], AppIcons.Icons["Keys.Z"]),
        new("X", "Walk", AppIcons.Icons["Keys.X"]),
        new("Alt", "Orbit", AppIcons.Icons["Keys.Alt"]),
        new("Shift", "Pan", AppIcons.Icons["Keys.Shift"]),
        new("Click", "Select", AppIcons.Icons["Keys.MouseLeft"]),
        new("Dbl-click", "Details", AppIcons.Icons["Keys.MouseLeftDouble"]),
        new("Ctrl+Dbl-click", "Open", AppIcons.Icons["Keys.Ctrl"], AppIcons.Icons["Keys.MouseLeftDouble"]),
        new("F11", "Fullscreen", AppIcons.Icons["Keys.F11"]),
        new("Ctrl+C", "Screenshot", AppIcons.Icons["Keys.Ctrl"], AppIcons.Icons["Keys.C"]),
    ];

    /// <summary>Rows of the trees, set by <see cref="LoadAsync"/>.</summary>
    private CheckRows LayerRows = null!;
    private CheckRows ToolBrushRows = null!;
    private CheckRows CollisionRows = null!;

    private readonly CameraGroup CameraGroup = new(tab, viewer.CameraPlaces);

    private readonly DockedDetails Details = new(tab, entities => viewer.GoTo(entities, isLink: true), viewer.Simulation);

    public override KeyHint[] KeyHints => Hints;

    protected override int SmallestPictureWidth => Details.IsShown ? SplitControl.SmallestWidth : base.SmallestPictureWidth;

    public override async Task LoadAsync(Job job)
    {
        await base.LoadAsync(job);

        LayerRows = new CheckRows(Viewer.Layers.Items, startsFolded: true, WorldLayer.Entities.Name);
        ToolBrushRows = new CheckRows(Viewer.ToolBrushes.Items, startsFolded: true);
        CollisionRows = new CheckRows(Viewer.Collision.Items, startsFolded: true);
        Viewer.Selection.ObjectClicked += Details.Show;

        if (Viewer.Map is { } map)
        {
            onMapLoaded?.Invoke(map);
        }
    }

    /// <summary>Opens the details of an object without moving the focus, for the tools of the automation server.</summary>
    public void OpenDetails(ObjectDescription description) => Details.Open(description);

    /// <summary>Builds the picture beside the details. The split is there without details too, so that the picture stays the same control.</summary>
    protected override void BuildPicture(Ui ui)
    {
        using (ui.Split(panelSide: PanelSide.Right))
        {
            Details.Build(ui);

            using (ui.SplitRest())
            {
                base.BuildPicture(ui);
            }
        }
    }

    protected override void BuildSidebar(Ui ui)
    {
        using (ui.Group("Render"))
        {
            ui.Checkbox("Show Wireframe", Viewer.IsWireframe);
        }

        if (ui.CheckTree("World Layers", LayerRows, Viewer.Layers.Checked.Value) is { } layer)
        {
            // Not the whole set, because the logic of the map can have switched other layers
            Viewer.Layers.Check(layer.Path, layer.IsChecked);
        }

        ui.CheckTree("Auto Vis Groups", ToolBrushRows, Viewer.ToolBrushes.Checked);
        ui.CheckTree("Collision", CollisionRows, Viewer.Collision.Checked);

        if (Viewer.Collision.HasShapes)
        {
            ui.Checkbox("Opaque Collision", Viewer.Collision.IsOpaque);
        }

        CameraGroup.Build(ui);

        if (Viewer.Map != null)
        {
            BuildWorld(ui);
        }

        BuildDebug(ui, hasTools: Viewer.Map == null, hasOccludedBounds: true);

        if (Viewer.Map != null)
        {
            BuildDepthOfField(ui);
        }
    }

    private void BuildWorld(Ui ui)
    {
        var world = Viewer.WorldRendering;

        using (ui.Group("World"))
        {
            if (world.HasSkybox)
            {
                ui.Checkbox("Show Skybox", world.ShowsSkybox);
            }

            ui.Checkbox("Show Fog", world.ShowsFog);
            ui.Checkbox("Show Volumetric Fog", world.ShowsVolumetricFog);
            ui.Checkbox("Color Correction", world.UsesColorCorrection);

            if (Viewer.SceneDebug.HasVisibility)
            {
                ui.Checkbox("PVS Culling", world.UsesVisibilityCulling);
            }

            if (world.HasVisibilityBoxes)
            {
                ui.Checkbox("Visibility Boxes", world.UsesVisibilityBoxes);
            }

            ui.Checkbox("GPU Culling", world.UsesGpuCulling);

            using (ui.Disable(!world.UsesGpuCulling.Value))
            {
                ui.Checkbox("GPU Occlusion Culling", world.UsesOcclusionCulling);
            }

            ui.Checkbox("Depth Prepass", world.UsesDepthPrepass);
            ui.Checkbox("Ambient Occlusion", world.UsesAmbientOcclusion);
            ui.Checkbox("Barn Lights", world.UsesBarnLights);
            ui.Checkbox("Tiled Light Culling", world.UsesTiledLightCulling);

            ui.Label($"Exposure: {world.Exposure.Value:0.00}");
            ui.Slider("Exposure", world.Exposure, 0, 10);
        }
    }

    private void BuildDepthOfField(Ui ui)
    {
        var depthOfField = Viewer.DepthOfField;

        using (ui.Group("Depth Of Field"))
        {
            ui.Checkbox("Enabled", depthOfField.IsEnabled);

            var isOff = !depthOfField.IsEnabled.Value;

            using (ui.Disable(isOff))
            using (ui.Hide(isOff))
            using (ui.Form())
            {
                BuildNumber(ui, "Focal Distance", depthOfField.FocalDistance, max: 10000);
                BuildNumber(ui, "Radius Scale", depthOfField.RadiusScale, max: 1);
                BuildNumber(ui, "Max Blur Size", depthOfField.MaxBlurSize, max: 100);
                BuildNumber(ui, "Near crisp", depthOfField.NearCrisp, max: 1000);
                BuildNumber(ui, "Near blurry", depthOfField.NearBlurry, max: 100);
                BuildNumber(ui, "Far crisp", depthOfField.FarCrisp, max: 10000);
                BuildNumber(ui, "Far blurry", depthOfField.FarBlurry, max: 10000);
            }
        }
    }

    private static void BuildNumber(Ui ui, string name, ViewerValue<float> value, double max)
    {
        using (ui.Item(name))
        using (ui.Row(name))
        {
            ui.NumberField("", value, min: 0, max);
        }
    }

    protected override void BuildLeftButtons(Ui ui)
    {
        if (Viewer.Map != null)
        {
            ui.ToggleButton("Show Tools", Viewer.Layers.ShowTools);
        }
    }

    protected override void BuildMiddleButtons(Ui ui)
    {
        if (Viewer.Simulation is not { } simulation)
        {
            return;
        }

        var isPlaying = simulation.State == SimulationState.Playing;
        var playName = isPlaying ? "Pause" : "Play";
        var playIcon = isPlaying ? "RendererPause" : "RendererPlay";

        // One button, so that a double click plays and pauses
        if (ui.IconButton(playName, AppIcons.Icons[playIcon], focusesMain: true))
        {
            var nextState = isPlaying ? SimulationState.Paused : SimulationState.Playing;
            simulation.Set(nextState);
        }

        using (ui.Disable(simulation.State == SimulationState.Stopped))
        {
            if (ui.IconButton("Stop", AppIcons.Icons["RendererStop"], focusesMain: true))
            {
                simulation.Set(SimulationState.Stopped);
            }
        }

        var isWalking = Viewer.ViewportInput.IsWalking;

        if (ui.ToggleButton("Walk", AppIcons.Icons["RendererWalk"], ref isWalking, focusesMain: true))
        {
            Viewer.ViewportInput.SetWalking(isWalking);
        }
    }
}
