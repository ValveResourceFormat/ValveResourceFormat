using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using SkiaSharp;
using ValvePak;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.App.PackageBrowser;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;
using Image = ValveResourceFormat.UI.Drawing.Image;

namespace Tests.Viewer
{
    /// <summary>Tests of the images that replace the icons in the grid of a package.</summary>
    public sealed class ThumbnailTest : IDisposable
    {
        private readonly TestApp TestApp = new(new TestPlatform(), new Size(1200, 700));
        private readonly EditedPackage Package = new();
        private readonly PackageFolder Root = new("test.vpk", null);

        private PackageView View => (PackageView)TestApp.App.ActiveTab.View!;

        private ControlEntry Files => TestApp.FindEntry("Files", Role.ListBox);

        /// <summary>Images in the picture of the window, from left to right and top to bottom.</summary>
        private Image[] ShownImages => [.. TestApp.Content.DrawList.Batches.ToArray().Select(static batch => batch.Source).OfType<Image>()];

        public void Dispose()
        {
            TestApp.Dispose();
            Package.Dispose();
        }

        private PackageEntry AddFile(string path, string sample)
        {
            var data = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Files", sample));
            return AddFile(path, data);
        }

        private PackageEntry AddFile(string path, byte[] data)
        {
            var file = Package.AddFile(path, data);
            Root.AddFile(file);
            return file;
        }

        private void Open()
        {
            Root.Sort();
            TestApp.ShowMainPage();
            var tab = new Tab(TestApp.App, "Package", AppIcons.Icons["File"], (tab, _) => Task.FromResult<View>(new PackageView(tab, Root)))
            {
                Context = new VrfGuiContext("test.vpk", null) { CurrentPackage = Package },
            };

            TestApp.Post(() => TestApp.App.ActiveTabs.Add(tab));
            TestApp.RunUntil(() => tab.View != null);
            Wait();
        }

        /// <summary>Waits for the rows, and then for the images of those that show.</summary>
        private void Wait()
        {
            TestApp.WaitForJobs();
            TestApp.WaitForJobs();
        }

        private void Act(ControlAction action, int row)
        {
            TestApp.Post(() => TestApp.Content.Act(Files, action, row: row));
            Wait();
        }

        /// <summary>A folder begins at its top after another one was scrolled, and a finished image shows again.</summary>
        [Test]
        public async Task VisibleFilesGetImages()
        {
            for (var i = 0; i < 40; i++)
            {
                AddFile($"{i:D2}.vsvg_c", "pip-left.vsvg_c");
            }

            AddFile("a/first.vsvg_c", "pip-left.vsvg_c");
            AddFile("a/second.vmdl_c", "pip-left.vsvg_c");
            Open();

            var visibleCount = Files.GetRows(0, Files.Total).Count(static row => row.Bounds != null);
            var atStart = ShownImages;
            await Assert.That(atStart.Length).IsEqualTo(visibleCount - 1);

            Act(ControlAction.ScrollIntoView, Files.Total - 1);
            await Assert.That(ShownImages.Intersect(atStart)).IsEmpty();
            await Assert.That(ShownImages).IsNotEmpty();

            Act(ControlAction.Open, 0);
            await Assert.That(ShownImages.Length).IsEqualTo(1);

            // Back to the top folder, which begins at the top again
            Act(ControlAction.Open, 0);
            Act(ControlAction.ScrollIntoView, 0);
            await Assert.That(ShownImages.Intersect(atStart)).IsNotEmpty();
        }

        /// <summary>A file with another content or type never shows the image from before.</summary>
        [Test]
        public async Task ChangedFilesLoseTheirImage()
        {
            var replaced = AddFile("replaced.vsvg_c", "pip-left.vsvg_c");
            var removed = AddFile("removed.vsvg_c", "pip-left.vsvg_c");
            var renamed = AddFile("renamed.vsvg_c", "pip-left.vsvg_c");
            var retyped = AddFile("retyped.vsvg_c", "pip-left.vsvg_c");
            Open();
            var before = ShownImages;
            await Assert.That(before.Length).IsEqualTo(4);

            TestApp.Post(() =>
            {
                var broken = Package.AddFile("new.vsvg_c", "no resource"u8.ToArray());
                Package.MoveFile(renamed, "another.vsvg_c");
                Package.MoveFile(retyped, "retyped.txt");
                Root.ChangeFiles([replaced, removed], [broken]);
                Root.Sort();
                View.ShowChange(new() { [replaced] = broken }, [removed], opened: null);
            });
            Wait();

            await Assert.That(ShownImages.Length).IsEqualTo(1);
            await Assert.That(before).Contains(ShownImages[0]);
        }

        /// <summary>Each soft edge of a decoded texture is not multiplied by alpha yet, and that of a stored picture is.</summary>
        [Test]
        [Arguments(SKAlphaType.Unpremul, SKColorType.Bgra8888, 4)]
        [Arguments(SKAlphaType.Unpremul, SKColorType.Bgra8888, 32)]
        [Arguments(SKAlphaType.Unpremul, SKColorType.RgbaF32, 5)]
        [Arguments(SKAlphaType.Premul, SKColorType.Bgra8888, 4)]
        public async Task ScalingKeepsColors(SKAlphaType alphaType, SKColorType colorType, int size)
        {
            using var bitmap = new SKBitmap(16, 16, colorType, alphaType);
            bitmap.Erase(new SKColor(255, 255, 255, 128));

            for (var x = 0; x < bitmap.Width; x += 2)
            {
                for (var y = 0; y < bitmap.Height; y++)
                {
                    bitmap.SetPixel(x, y, SKColors.Transparent);
                }
            }

            var pixels = ThumbnailFactory.DrawBitmap(bitmap, size).Pixels.ToArray();
            var alphas = pixels.Chunk(4).Select(static pixel => pixel[3]).Distinct().Order().ToArray();
            var isWhite = pixels.Chunk(4).All(static pixel => pixel.All(channel => channel == pixel[3]));

            await Assert.That(isWhite).IsTrue();

            if (size < bitmap.Width)
            {
                // No column is left out
                await Assert.That(alphas).All(static alpha => alpha is 63 or 64);
            }
            else
            {
                await Assert.That(string.Join(' ', alphas)).IsEqualTo("0 128");
            }
        }

        /// <summary>The longer side fills the square, and the other one is centered.</summary>
        [Test]
        [Arguments(40, 20, "0 5 20 10")]
        [Arguments(3, 2, "0 3 20 13")]
        [Arguments(1, 1000, "9 0 1 20")]
        public async Task PictureIsCentered(int width, int height, string expected)
        {
            using var bitmap = new SKBitmap(width, height);
            bitmap.Erase(SKColors.Red);
            var image = ThumbnailFactory.DrawBitmap(bitmap, 20);
            var drawn = Enumerable.Range(0, 400).Where(index => image.Pixels[index * 4 + 3] != 0).ToArray();
            var left = drawn.Min(static index => index % 20);
            var top = drawn.Min(static index => index / 20);
            var right = drawn.Max(static index => index % 20) + 1;
            var bottom = drawn.Max(static index => index / 20) + 1;

            await Assert.That($"{left} {top} {right - left} {bottom - top}").IsEqualTo(expected);
        }

        /// <summary>A turn moves the upper left pixel to the upper right.</summary>
        [Test]
        public async Task FaceIsTurnedClockwise()
        {
            using var face = new SKBitmap(2, 2);
            face.Erase(SKColors.Transparent);
            face.SetPixel(0, 0, SKColors.Red);

            var alphas = ThumbnailFactory.DrawBitmap(face, 2, isTurned: true).Pixels.ToArray().Chunk(4).Select(static pixel => pixel[3]);

            await Assert.That(string.Join(' ', alphas)).IsEqualTo("0 255 0 0");
        }
    }
}
