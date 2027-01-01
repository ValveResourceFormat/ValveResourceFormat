using System.Diagnostics;
using OpenTK.Mathematics;
using SkiaSharp;
using ValveResourceFormat.App.Drawing;
using ValveResourceFormat.Renderer;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.App.Viewers;

/// <summary>Viewer for a single object on a grid, in the default light.</summary>
internal abstract class GLSingleNodeViewer : GLSceneViewer
{
    private static readonly Color4 Transparent = new(0f, 0f, 0f, 0f);

    public SceneDisplay Display { get; }

    protected override bool ShowsGrid => Display.HasGrid;

    protected GLSingleNodeViewer(ViewerSetup setup) : base(setup)
    {
        Display = new SceneDisplay(Values, Renderer);

        // Draws everything, also outside of the picture
        Renderer.LockedCullFrustum = Frustum.CreateEmpty();
    }

    protected override void PreSceneLoad()
    {
        base.PreSceneLoad();
        LoadDefaultLighting();
        Renderer.BaseBackground!.IsLight = Theme == Theme.Light;
    }

    protected override void AddTexts()
    {
        if (ShowsGrid)
        {
            Display.DrawAxisNames(TextRenderer);
        }
    }

    /// <summary>Draws only the main scene again, and reads it with a transparent background.</summary>
    protected internal override SKBitmap ReadPictureToCopy()
    {
        Debug.Assert(MainFramebuffer != null);

        return ReadTransparent(MainFramebuffer.Width, MainFramebuffer.Height, target =>
        {
            using var scope = GraphicsContext.RenderState.Scope();

            var clearColor = MainFramebuffer.ClearColor;
            MainFramebuffer.ClearColor = Transparent;
            MainFramebuffer.BindAndClear();
            MainFramebuffer.ClearColor = clearColor;

            Renderer.DrawMainScene();
            Renderer.PostprocessRender(MainFramebuffer, target);
        });
    }
}
