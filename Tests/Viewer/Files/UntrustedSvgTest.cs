using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using SkiaSharp;
using ValveResourceFormat.App.Files;

namespace Tests.Viewer
{
    /// <summary>Tests of SVG files that are not part of the app.</summary>
    public class UntrustedSvgTest
    {
        private static UntrustedSvg Load(string attributes, string content = "")
        {
            var text = $"""<svg xmlns="http://www.w3.org/2000/svg" xmlns:xlink="http://www.w3.org/1999/xlink" {attributes}>{content}</svg>""";
            return new UntrustedSvg(new MemoryStream(Encoding.UTF8.GetBytes(text)));
        }

        [Test]
        [Arguments(48, 126, 0.1f, 390, 1024)]
        [Arguments(48, 126, 11.642f, 780, 2048)]
        [Arguments(48, 126, 101.587f, 1560, 4096)]
        [Arguments(6000, 3000, 0.2f, 4096, 2048)]
        public async Task CopyGrowsWithTheZoom(int width, int height, float zoom, int copiedWidth, int copiedHeight)
        {
            using var image = Load($"""width="{width}" height="{height}" """);
            await Assert.That(image.GetCopySize(zoom)).IsEqualTo(new Vector2(copiedWidth, copiedHeight));
        }

        /// <summary>A drawing needs at least one pixel, and has to fit into a texture.</summary>
        [Test]
        [Arguments(1000, 4, 0.1f, 100, 1)]
        [Arguments(40000, 100, 1f, 16384, 40)]
        public async Task DrawingFitsIntoATexture(int width, int height, float zoom, int drawnWidth, int drawnHeight)
        {
            using var image = Load($"""width="{width}" height="{height}" """);
            using var drawing = image.Draw(image.Size * zoom);
            await Assert.That(drawing.Info.Size).IsEqualTo(new SKSizeI(drawnWidth, drawnHeight));
        }

        /// <summary>A file beside the image can't be read, and an image inside of the document can.</summary>
        [Test]
        public async Task OtherFilesAreNotRead()
        {
            using var red = new SKBitmap(4, 4);
            red.Erase(SKColors.Red);
            using var png = red.Encode(SKEncodedImageFormat.Png, 100);
            var path = Path.Combine(AppContext.BaseDirectory, $"{nameof(UntrustedSvgTest)}-{Guid.NewGuid()}.png");
            await File.WriteAllBytesAsync(path, png.ToArray());

            try
            {
                await Assert.That(HasRed(path)).IsFalse();
                await Assert.That(HasRed(new Uri(path).AbsoluteUri)).IsFalse();
                await Assert.That(HasRed($"data:image/png;base64,{Convert.ToBase64String(png.Span)}")).IsTrue();
            }
            finally
            {
                File.Delete(path);
            }

            static bool HasRed(string address)
            {
                using var image = Load("""width="40" height="40" """, $"""<image width="40" height="40" xlink:href="{address}"/>""");
                using var drawing = image.Draw(image.Size);
                return drawing.Pixels.Contains(SKColors.Red);
            }
        }

        /// <summary>The address of an SVG font is not opened. The file there is broken, which would fail the load.</summary>
        [Test]
        public async Task OtherFilesAreNotReadAsFonts()
        {
            var path = Path.Combine(AppContext.BaseDirectory, $"{nameof(UntrustedSvgTest)}-{Guid.NewGuid()}.svg");
            await File.WriteAllTextAsync(path, "<svg");

            try
            {
                using var image = Load("""width="40" height="40" """, $"""
                    <font-face font-family="Foo"><font-face-src><font-face-uri xlink:href="{new Uri(path).AbsoluteUri}#a"/></font-face-src></font-face>
                    <text y="20" font-family="Foo">ab</text>
                    """);
                await Assert.That(image.Size).IsEqualTo(new Vector2(40, 40));
            }
            finally
            {
                File.Delete(path);
            }
        }
    }
}
