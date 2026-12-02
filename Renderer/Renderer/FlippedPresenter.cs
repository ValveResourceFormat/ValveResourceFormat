using OpenTK.Graphics.OpenGL;

namespace ValveResourceFormat.Renderer;

/// <summary>
/// Draws a single sample color target to the window with its rows reversed, since offscreen targets store the top row first.
/// The copy is a draw because a blit into the window fails when the driver multisamples it with another sample count.
/// </summary>
public sealed class FlippedPresenter
{
    private readonly RendererContext rendererContext;
    private readonly Shader shader;

    /// <summary>Initializes the presenter.</summary>
    /// <param name="rendererContext">Renderer context for loading the shader and the empty vertex array.</param>
    public FlippedPresenter(RendererContext rendererContext)
    {
        this.rendererContext = rendererContext;
        shader = rendererContext.ShaderLoader.LoadShader("copy_flipped");
    }

    /// <summary>Draws the color of <paramref name="source"/> to the window, unchanged.</summary>
    /// <param name="source">Single sample framebuffer of the window size.</param>
    public void Present(Framebuffer source)
    {
        Framebuffer.GLDefaultFramebuffer.Bind(FramebufferTarget.Framebuffer);
        GraphicsContext.RenderState.SetViewport(0, 0, source.Width, source.Height);

        // Drawn, since a blit into a window the driver multisamples with another sample count fails
        using (GraphicsContext.RenderState.ScopeDynamic(scissorTest: false))
        using (GraphicsContext.RenderState.Scope(depthTest: false, depthWrite: false, blend: false, colorWriteMask: RsColorWriteEnableBits.All, framebufferSrgb: false))
        {
            shader.Use();
            shader.SetTexture(0, "g_tSource", source.Color);

            GL.BindVertexArray(rendererContext.MeshBufferCache.EmptyVAO);
            GL.DrawArrays(PrimitiveType.Triangles, 0, 3);
        }
    }
}
