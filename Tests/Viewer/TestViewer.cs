using System.Threading;
using Microsoft.Extensions.Logging.Abstractions;
using OpenTK.Graphics.OpenGL;
using Source2Viewer.Drawing;
using Source2Viewer.Platform;
using ValveResourceFormat.IO;
using ValveResourceFormat.Renderer;

namespace Tests.Viewer
{
    /// <summary>A viewer that draws nothing, and lets the test say what happens in each step.</summary>
    internal sealed class TestViewer : GLThread
    {
        private static readonly GameFileLoader FileLoader = new(null, null);

        public Action? OnLoad { get; init; }
        public Action? OnDraw { get; init; }
        public Action? OnDisposeGraphics { get; init; }

        /// <summary>The thread of the viewer, null before the load.</summary>
        public Thread? Thread { get; private set; }

        public RendererContext Context => RendererContext;

        private TestViewer(IPlatform platform, RendererContext rendererContext) : base(platform, rendererContext)
        {
        }

        public static TestViewer Create(IPlatform platform, Action? load = null, Action? draw = null, Action? disposeGraphics = null)
        {
            GL.LoadBindings(new PlatformBindings(platform));

#pragma warning disable CA2000 // The viewer disposes its context
            return new TestViewer(platform, new RendererContext(FileLoader, NullLogger.Instance))
#pragma warning restore CA2000
            {
                OnLoad = load,
                OnDraw = draw,
                OnDisposeGraphics = disposeGraphics,
            };
        }

        protected override void Load()
        {
            Thread = Thread.CurrentThread;
            OnLoad?.Invoke();
        }

        protected override void Draw() => OnDraw?.Invoke();

        protected override void DisposeGraphics() => OnDisposeGraphics?.Invoke();
    }
}
