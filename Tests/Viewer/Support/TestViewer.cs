using Microsoft.Extensions.Logging.Abstractions;
using OpenTK.Graphics.OpenGL;
using ValveResourceFormat.App.Drawing;
using ValveResourceFormat.App.Platform;
using ValveResourceFormat.IO;
using ValveResourceFormat.Renderer;

namespace Tests.Viewer
{
    /// <summary>Viewer that draws nothing, and runs a callback of the test in each step.</summary>
    internal sealed class TestViewer : GLThread
    {
        private static readonly GameFileLoader FileLoader = new(null, null);

        public Action? OnLoad { get; init; }
        public Action? OnDraw { get; init; }
        public Action? OnStopSound { get; init; }
        public Action? OnDisposeGraphics { get; init; }

        public RendererContext Context => RendererContext;

        private TestViewer(IPlatform platform, RendererContext rendererContext) : base(platform, rendererContext)
        {
        }

        public static TestViewer Create(IPlatform platform, Action? load = null, Action? draw = null, Action? stopSound = null, Action? disposeGraphics = null)
        {
            GL.LoadBindings(new PlatformBindings(platform));

#pragma warning disable CA2000 // The viewer disposes the context
            return new TestViewer(platform, new RendererContext(FileLoader, NullLogger.Instance))
#pragma warning restore CA2000
            {
                OnLoad = load,
                OnDraw = draw,
                OnStopSound = stopSound,
                OnDisposeGraphics = disposeGraphics,
            };
        }

        protected override void Load() => OnLoad?.Invoke();

        protected override void Draw(bool hasRunWork) => OnDraw?.Invoke();

        protected override void StopSound() => OnStopSound?.Invoke();

        protected override void DisposeGraphics() => OnDisposeGraphics?.Invoke();
    }
}
