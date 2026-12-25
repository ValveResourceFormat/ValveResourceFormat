#if DEBUG
using System.Diagnostics;
using OpenTK.Graphics.OpenGL;
using OpenTK.Mathematics;
using Source2Viewer.Platform;
using Source2Viewer.UI.Base;
using ValveResourceFormat.CompiledShader;
using ValveResourceFormat.Renderer;

namespace Source2Viewer.Drawing;

/// <summary>A viewer that only clears its picture in a changing color, to try the thread and the pictures of a viewer.</summary>
internal sealed class ColorViewer : GLThread
{
    /// <summary>Seconds until the first color comes again.</summary>
    private const float Period = 10;

    private readonly float FirstHue;
    private readonly long Started = Stopwatch.GetTimestamp();

    private Framebuffer? Backbuffer;

    public ViewerPictures Pictures { get; }

    /// <summary>How many frames the viewer has drawn.</summary>
    public long PaintedFrames { get; private set; }

    /// <param name="platform">The platform that makes the hidden window of the context.</param>
    /// <param name="rendererContext">The context that only this viewer uses and disposes.</param>
    /// <param name="uiQueue">Queue of the UI thread, which shows the pictures.</param>
    /// <param name="firstHue">Place of the first color in the color circle, from 0 to 1.</param>
    public ColorViewer(IPlatform platform, RendererContext rendererContext, ThreadQueue uiQueue, float firstHue)
        : base(platform, rendererContext)
    {
        FirstHue = firstHue;
        Pictures = new ViewerPictures(platform, uiQueue, Queue);
    }

    protected override void Load()
    {
        Backbuffer = Framebuffer.Prepare(nameof(Backbuffer), 4, 4, 0, ImageFormat.RGBA8888, null);
        Backbuffer.ClearMask = ClearBufferMask.ColorBufferBit;
        Backbuffer.Initialize();
    }

    protected override void Draw()
    {
        if (!Pictures.TryBegin(out var size))
        {
            return;
        }

        var hue = (FirstHue + (float)Stopwatch.GetElapsedTime(Started).TotalSeconds / Period) % 1f;

        Backbuffer!.Resize(size.Width, size.Height);
        Backbuffer.ClearColor = Color4.FromHsv(new OpenTK.Mathematics.Vector4(hue, 0.6f, 0.9f, 1f));
        Backbuffer.BindAndClear();

        Pictures.Finish(Backbuffer);
        PaintedFrames++;

        // The color changes all the time, so the next frame follows at once when there is a picture for it
        Queue.Wake();
    }

    protected override void DisposeGraphics() => Backbuffer?.Delete();
}
#endif
