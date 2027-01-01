using System.Diagnostics;
using ValveResourceFormat.App.Drawing;
using ValveResourceFormat.Renderer;
using ValveResourceFormat.Renderer.Editor.Selection;
using ValveResourceFormat.Renderer.Materials;
using ValveResourceFormat.Renderer.Shaders;

namespace ValveResourceFormat.App.Viewers;

/// <summary>Render modes of a 3D view, which show one part of the shading, such as the normals. All methods are for the viewer thread.</summary>
internal sealed class SceneRenderModes
{
    private readonly Renderer.Renderer Renderer;
    private readonly QuadOverdraw QuadOverdraw;

    private SelectionVisuals? SelectionVisuals;

    /// <summary>Shader for the modes that color everything by an id, such as "ObjectId", set by <see cref="Load"/>.</summary>
    private Shader? IdShader;

    /// <summary>Whether <see cref="IdShader"/> draws the current mode.</summary>
    private bool ShowsIds;

    /// <summary>Offered modes on the viewer thread, published as <see cref="Available"/>.</summary>
    private RenderModeList OfferedModes = new(new HashSet<string>());

    /// <summary>Mode on the viewer thread, published as <see cref="Current"/>.</summary>
    private string AppliedMode = RenderModeList.Default;

    /// <summary>Render modes that the shaders of the scene support. Objects that appear later add none.</summary>
    public ViewerValue<RenderModeList> Available { get; }

    /// <summary>Name of the render mode, one of <see cref="Available"/>.</summary>
    public ViewerValue<string> Current { get; }

    /// <summary>Whether the mode is <see cref="RenderModeList.Cubemaps"/>. Viewer thread only.</summary>
    public bool IsCubemaps => AppliedMode == RenderModeList.Cubemaps;

    /// <param name="values">Values of the viewer.</param>
    /// <param name="renderer">Renderer that draws the scenes.</param>
    public SceneRenderModes(ViewerValues values, Renderer.Renderer renderer)
    {
        Renderer = renderer;
        QuadOverdraw = new QuadOverdraw(renderer.RendererContext);
        Available = values.Add(() => OfferedModes);
        Current = values.Add(() => AppliedMode, Choose);
    }

    /// <summary>Loads the shaders of the modes that need their own.</summary>
    /// <param name="selectionVisuals">Outline and helpers of the selection, which also show the light of some modes.</param>
    public void Load(SelectionVisuals selectionVisuals)
    {
        IdShader = Renderer.RendererContext.ShaderLoader.LoadShader("picking", ("F_DEBUG_PICKER", 1));
        SelectionVisuals = selectionVisuals;
        QuadOverdraw.Load();
    }

    /// <summary>Updates the offered modes, and resets a mode that the shaders no longer support.</summary>
    public void UpdateList()
    {
        Debug.Assert(IdShader != null);

        var supportedModes = new HashSet<string>(IdShader.RenderModes);
        supportedModes.UnionWith(QuadOverdraw.SceneShader.RenderModes);

        foreach (var node in Renderer.Scene.AllNodes)
        {
            supportedModes.UnionWith(node.GetSupportedRenderModes());
        }

        OfferedModes = new RenderModeList(supportedModes);

        if (OfferedModes.IndexOf(AppliedMode) < 0)
        {
            Apply(RenderModeList.Default);
        }
    }

    /// <summary>Applies a choice of the user, unless a reload of the shaders has removed the mode meanwhile.</summary>
    private void Choose(string mode)
    {
        if (OfferedModes.IndexOf(mode) >= 0)
        {
            Apply(mode);
        }
    }

    private void Apply(string mode)
    {
        Debug.Assert(IdShader != null);
        Debug.Assert(SelectionVisuals != null);

        AppliedMode = mode;

        Renderer.Settings.RenderMode = RenderModes.GetShaderId(mode);
        Renderer.Settings.EnableCompaction = mode != "Meshlets";
        Renderer.Postprocess.Enabled = mode == RenderModeList.Default;

        ShowsIds = IdShader.RenderModes.Contains(mode);
        QuadOverdraw.SetRenderMode(mode);

        SelectionVisuals.LightingBindings = mode switch
        {
            RenderModeList.Cubemaps => LightingBindingDisplay.EnvMaps,
            "Irradiance" or "Illumination" => LightingBindingDisplay.LightProbe,
            _ => LightingBindingDisplay.None,
        };
    }

    /// <summary>Draws all scenes with the current mode.</summary>
    public void Render(Scene.RenderContext renderContext)
    {
        if (ShowsIds)
        {
            renderContext.ReplacementShader = IdShader;
        }

        if (!QuadOverdraw.IsActive)
        {
            Renderer.Render(renderContext);
            return;
        }

        QuadOverdraw.Prepare(renderContext.Framebuffer.Width, renderContext.Framebuffer.Height);
        Renderer.Render(renderContext);

        using (new GLDebugGroup("Quad Overdraw Counting Pass"))
        {
            QuadOverdraw.BeginCountingPass(renderContext.Framebuffer);
            Renderer.RenderScenesWithView(renderContext with { OverdrawShader = QuadOverdraw.SceneShader });
            QuadOverdraw.EndCountingPass(renderContext.Framebuffer);
        }

        QuadOverdraw.Render();
    }

    /// <summary>Frees the buffer of <see cref="QuadOverdraw"/>, which the next frame in that mode allocates again.</summary>
    public void DeleteBuffer() => QuadOverdraw.Dispose();
}
