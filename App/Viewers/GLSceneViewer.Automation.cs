#if DEBUG
using System.Diagnostics;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using OpenTK.Graphics.OpenGL;
using ValveResourceFormat.Renderer;
using ValveResourceFormat.Renderer.Editor.Picking;

namespace ValveResourceFormat.App.Viewers;

/// <summary>Picking for the tools of the automation server. Viewer thread only.</summary>
partial class GLSceneViewer
{
    /// <summary>Draws a frame, also while the view is hidden, and finds what is drawn at a pixel. Selects and opens nothing.</summary>
    /// <param name="pixel">Pixel from the upper left corner.</param>
    /// <param name="size">Size of the view in pixels.</param>
    /// <param name="read">Callback for the result. Runs right after the frame, because the scene numbers its nodes anew when some come or go.</param>
    /// <param name="token">Token that ends the wait.</param>
    internal Task<T> Pick<T>(Point pixel, Size size, Func<PickResult, T> read, CancellationToken token)
        => DrawFrames(1, size, () => read(ReadPixel(pixel)), token);

    /// <summary>Draws the ids of the nodes with the camera of the last frame. Not with the picker of <see cref="Selection"/>, because tools also pick in a view without selectable objects.</summary>
    private PickResult ReadPixel(Point pixel)
    {
        Debug.Assert(MainFramebuffer != null);

        var result = default(PickResult);
        var picker = new ScenePicker(RendererContext, picked => result = picked);

        try
        {
            picker.Resize(MainFramebuffer.Width, MainFramebuffer.Height);
            picker.Request(new PickRequest(pixel.X, pixel.Y, PickIntent.Select));
            picker.Render(Renderer, new Scene.RenderContext
            {
                Camera = Renderer.Camera,
                Framebuffer = MainFramebuffer,
                Textures = Renderer.Textures,
                Scene = Scene,
            });
            picker.DispatchResults();
            return result;
        }
        finally
        {
            picker.Delete();

            // OnPaintTexts draws into it next
            Backbuffer!.Bind(FramebufferTarget.Framebuffer);
        }
    }
}
#endif
