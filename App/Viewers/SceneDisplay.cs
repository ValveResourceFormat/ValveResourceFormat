using ValveResourceFormat.App.Drawing;
using ValveResourceFormat.Renderer;
using ValveResourceFormat.Utils;

namespace ValveResourceFormat.App.Viewers;

/// <summary>Values of the group "Display" in the sidebar: the background and the grid with the names of the axes. All methods are for the viewer thread.</summary>
internal sealed class SceneDisplay
{
    /// <summary>Distance of the names of the axes from the origin, in world units. Just outside of the finer square of the grid.</summary>
    private const float AxisNameDistance = 144f;

    /// <summary>Font size of the names of the axes in pixels at 100% scale.</summary>
    private const float AxisNameScale = 10f;

    // Colors of the axes in grid.frag.slang
    private static readonly Color32 ColorX = new(0.9f, 0.2f, 0.2f, 1f);
    private static readonly Color32 ColorY = new(0.2f, 0.8f, 0.2f, 1f);

    private readonly Renderer.Renderer Renderer;

    /// <summary>Whether the grid shows, published as <see cref="ShowsGrid"/>.</summary>
    public bool HasGrid { get; private set; } = true;

    public ViewerValue<bool> IsBackgroundLight { get; }

    /// <summary>Whether the background has a single color, to cut out the object from a picture.</summary>
    public ViewerValue<bool> IsBackgroundSolid { get; }

    public ViewerValue<bool> ShowsGrid { get; }

    /// <param name="values">Values of the viewer.</param>
    /// <param name="renderer">Renderer with the background, which is there from the load on.</param>
    public SceneDisplay(ViewerValues values, Renderer.Renderer renderer)
    {
        Renderer = renderer;

        IsBackgroundLight = values.Add(() => renderer.BaseBackground!.IsLight, isOn => renderer.BaseBackground!.IsLight = isOn);
        IsBackgroundSolid = values.Add(() => renderer.BaseBackground!.IsSolid, isOn => renderer.BaseBackground!.IsSolid = isOn);
        ShowsGrid = values.Add(() => HasGrid, isOn => HasGrid = isOn);
    }

    /// <summary>Adds the names of the axes, which the scene can hide.</summary>
    public void DrawAxisNames(TextRenderer textRenderer)
    {
        DrawAxisName(textRenderer, "+X", Vector3.UnitX, ColorX);
        DrawAxisName(textRenderer, "-X", -Vector3.UnitX, ColorX);
        DrawAxisName(textRenderer, "+Y", Vector3.UnitY, ColorY);
        DrawAxisName(textRenderer, "-Y", -Vector3.UnitY, ColorY);
    }

    private void DrawAxisName(TextRenderer textRenderer, string name, Vector3 direction, Color32 color)
    {
        textRenderer.AddTextBillboard(direction * AxisNameDistance, new TextRenderer.TextRenderRequest
        {
            Scale = AxisNameScale,
            Color = color,
            Text = name,
            CenterVertical = true,
            CenterHorizontal = true,
        }, Renderer.Camera, depthMask: true);
    }
}
