using System.Threading.Tasks;
using OpenTK.Graphics.OpenGL;
using SkiaSharp;
using ValveResourceFormat;
using ValveResourceFormat.App.Drawing;
using ValveResourceFormat.App.Platform;

namespace Tests.Viewer
{
    public class GLTextureDecoderTest
    {
        /// <summary>Time after which the decoder counts as stuck.</summary>
        private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

        /// <summary>A caller that waits for a texture goes on when the decoder closes or has no context. Later ones don't wait.</summary>
        [Test]
        [Arguments(true)]
        [Arguments(false)]
        public async Task CallersGoOnWithoutTheDecoder(bool closesBeforeStart)
        {
            var platform = new TestPlatform
            {
                MakeContextWindow = static () => Task.FromException<PlatformWindow>(new InvalidOperationException("The test has no OpenGL")),
            };

            GL.LoadBindings(new PlatformBindings(platform));
            var decoder = new GLTextureDecoder(platform);

            // Before the start, so that the request is queued
            var waiting = Task.Run(() => Decode(decoder));

            if (closesBeforeStart)
            {
                await decoder.CloseAsync().WaitAsync(Timeout);
            }
            else
            {
                decoder.Start();
            }

            await Assert.That(await waiting.WaitAsync(Timeout)).IsFalse();
            await Assert.That(await Task.Run(() => Decode(decoder)).WaitAsync(Timeout)).IsFalse();
        }

        private static bool Decode(GLTextureDecoder decoder)
        {
            using var resource = new Resource();
            using var bitmap = new SKBitmap(4, 4);
            return decoder.Decode(bitmap, resource, 0, 0, 0, 0);
        }
    }
}
