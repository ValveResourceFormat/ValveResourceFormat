using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging.Abstractions;
using OpenTK.Graphics.OpenGL;
using SkiaSharp;
using ValveResourceFormat.App.Configuration;
using ValveResourceFormat.App.Drawing;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.App.Platform;
using ValveResourceFormat.App.Viewers;
using ValveResourceFormat.IO;
using ValveResourceFormat.Renderer;

namespace Tests.Viewer
{
    /// <summary>Tests of the image files that a viewer saves.</summary>
    [NotInParallel([nameof(Settings), nameof(Automation)])]
    public sealed class PictureExportTest : IDisposable
    {
        /// <summary>Viewer with a red picture, or an error in place of it.</summary>
        private sealed class RedViewer(ViewerSetup setup) : GLBaseControl(setup)
        {
            public bool Fails { get; set; }

            protected override void OnPaint(float frameTime, Framebuffer target)
            {
            }

            protected internal override SKBitmap ReadFrame()
            {
                if (Fails)
                {
                    throw new InvalidOperationException("No picture");
                }

                var picture = new SKBitmap(8, 4, SKColorType.Bgra8888, SKAlphaType.Opaque);
                picture.Erase(SKColors.Red);
                return picture;
            }
        }

        private readonly string Folder = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, $"{nameof(PictureExportTest)}-{Guid.NewGuid()}")).FullName;
        private readonly GameFileLoader Files = new(null, null);
        private readonly TestPlatform Platform = new();
        private readonly TestApp TestApp;
        private readonly RedViewer Viewer;
        private readonly PictureExport Export;

        public PictureExportTest()
        {
            TestApp = new TestApp(Platform, new Size(870, 600));
            TestApp.ShowMainPage();

            var path = Path.Combine(Folder, "a.b.txt");
            File.WriteAllText(path, "Text");
            TestApp.OpenFile(path);

            GL.LoadBindings(new PlatformBindings(Platform));
#pragma warning disable CA2000 // The viewer disposes the context
            Viewer = new RedViewer(new ViewerSetup(Platform, TestApp.App.UiQueue, new RendererContext(Files, NullLogger.Instance)));
#pragma warning restore CA2000
            Export = new PictureExport(TestApp.App.ActiveTab, Viewer);
        }

        public void Dispose()
        {
            TestApp.RunUntilEnded(Viewer.CloseAsync());
            Settings.Change(static _ => new AppConfig());
            TestApp.CloseTabs();
            TestApp.Dispose();
            Files.Dispose();
            Directory.Delete(Folder, recursive: true);
        }

        private AppTask Save(string name, int type)
        {
            Platform.SavedFile = new ChosenFile(Path.Combine(Folder, name), type);
            var earlierCount = TestApp.App.Tasks.Count;
            TestApp.Post(Export.Start);
            TestApp.RunUntil(() => TestApp.App.Tasks.Count > earlierCount && TestApp.App.Tasks[^1].HasEnded);
            return TestApp.App.Tasks[^1];
        }

        [Test]
        [Arguments("a.b.png", 0, "a.b.png", SKEncodedImageFormat.Png)]
        [Arguments("a.b.png", 1, "a.b.jpg", SKEncodedImageFormat.Jpeg)]
        public async Task ExtensionFitsTheFormat(string name, int type, string expectedName, SKEncodedImageFormat expectedFormat)
        {
            Viewer.Start();
            var task = Save(name, type);
            await Assert.That(task.Errors).IsEmpty();

            using var codec = SKCodec.Create(Path.Combine(Folder, expectedName));
            await Assert.That(codec.EncodedFormat).IsEqualTo(expectedFormat);
            await Assert.That(codec.Info.Size).IsEqualTo(new SKSizeI(8, 4));
        }

        [Test]
        public async Task FileStaysWithoutAPicture()
        {
            var path = Path.Combine(Folder, "old.png");
            await File.WriteAllTextAsync(path, "Old");

            Viewer.Start();
            Viewer.Fails = true;
            var task = Save("old.png", 0);
            await Assert.That(task.Errors.Single().Message).IsEqualTo("No picture");

            TestApp.RunUntilEnded(Viewer.CloseAsync());
            task = Save("old.png", 0);
            await Assert.That(task.Errors).IsEmpty();
            await Assert.That(task.Job.IsCancelled).IsTrue();
            await Assert.That(await File.ReadAllTextAsync(path)).IsEqualTo("Old");
        }
    }
}
