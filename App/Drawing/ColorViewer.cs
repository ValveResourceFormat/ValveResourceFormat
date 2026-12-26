#if DEBUG
using System.Diagnostics;
using OpenTK.Graphics.OpenGL;
using OpenTK.Mathematics;
using ValveResourceFormat.App.Platform;
using ValveResourceFormat.CompiledShader;
using ValveResourceFormat.Renderer;
using ValveResourceFormat.UI.Base;

namespace ValveResourceFormat.App.Drawing;

/// <summary>Test viewer that fills the view with a changing color.</summary>
internal sealed class ColorViewer : GLThread
{
    /// <summary>Duration of a full hue cycle in seconds.</summary>
    private const float Period = 10;

    private readonly float FirstHue;
    private readonly long Started = Stopwatch.GetTimestamp();

    private Framebuffer? Backbuffer;

    public ViewerPictures Pictures { get; }

    public long PaintedFrames { get; private set; }

    /// <param name="platform">Platform that creates the hidden window of the OpenGL context.</param>
    /// <param name="rendererContext">Renderer context that the viewer owns and disposes.</param>
    /// <param name="uiQueue">Queue of the UI thread.</param>
    /// <param name="firstHue">Hue of the first frame, from 0 to 1.</param>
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

        // Draw again as soon as a picture is free, because the color always changes
        Queue.Wake();
    }

    protected override void DisposeGraphics() => Backbuffer?.Delete();
}
#endif
