using System.Diagnostics;
using OpenTK.Graphics.OpenGL;
using SkiaSharp;
using ValveResourceFormat.App.Platform;
using ValveResourceFormat.Renderer;

namespace ValveResourceFormat.App.Graphs;

/// <summary>Lets Skia draw into a framebuffer of a viewer. Needs the OpenGL context of the viewer in all methods, also to dispose.</summary>
/// <param name="platform">Platform that finds the functions of OpenGL.</param>
internal sealed class SkiaSurface(IPlatform platform) : IDisposable
{
    private GRGlInterface? Functions;
    private GRContext? Context;
    private GRBackendRenderTarget? Target;
    private SKSurface? Surface;

    /// <summary>Begins to draw a frame. Call <see cref="End"/> afterwards.</summary>
    /// <param name="framebuffer">Framebuffer with the top row first, the same one in each call.</param>
    public SKCanvas Begin(Framebuffer framebuffer)
    {
        // Skia assumes the default clip origin
        GL.ClipControl(ClipOrigin.LowerLeft, ClipDepthMode.ZeroToOne);

        if (Context == null)
        {
            Functions = GRGlInterface.Create(platform.GetGLFunction) ?? throw new InvalidOperationException("Skia found no functions of OpenGL");
            Context = GRContext.CreateGl(Functions) ?? throw new InvalidOperationException("Skia can't use the OpenGL context");
        }
        else
        {
            // The viewer calls OpenGL between the frames. With an outdated state, masks and layers break at some zoom levels.
            Context.ResetContext();
        }

        if (Target == null || Target.Width != framebuffer.Width || Target.Height != framebuffer.Height)
        {
            DisposeSurface();

            var info = new GRGlFramebufferInfo((uint)framebuffer.FboHandle, SKColorType.Rgba8888.ToGlSizedFormat());
            Target = new GRBackendRenderTarget(framebuffer.Width, framebuffer.Height, sampleCount: 0, stencilBits: 0, info);
            Surface = SKSurface.Create(Context, Target, GRSurfaceOrigin.TopLeft, SKColorType.Rgba8888)
                ?? throw new InvalidOperationException("Skia can't draw into the framebuffer");
        }

        return Surface!.Canvas;
    }

    /// <summary>Draws everything since <see cref="Begin"/>, and restores the state of the renderer.</summary>
    /// <param name="renderState">State of the OpenGL context.</param>
    public void End(RenderStateTracker renderState)
    {
        Debug.Assert(Context != null);
        Context.Flush();

        GL.ClipControl(ClipOrigin.UpperLeft, ClipDepthMode.ZeroToOne);
        renderState.Resync();
    }

    /// <summary>Frees the memory on the graphics card until the next frame.</summary>
    public void Trim()
    {
        DisposeSurface();
        Context?.PurgeResources();
    }

    private void DisposeSurface()
    {
        Surface?.Dispose();
        Surface = null;
        Target?.Dispose();
        Target = null;
    }

    public void Dispose()
    {
        DisposeSurface();

        // Dispose alone leaves the textures and programs to the other contexts, which share them
        Context?.AbandonContext(releaseResources: true);
        Context?.Dispose();
        Functions?.Dispose();
    }
}
