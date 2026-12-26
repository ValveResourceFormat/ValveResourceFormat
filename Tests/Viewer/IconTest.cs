using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Source2Viewer.Files;
using Source2Viewer.UI.Drawing;
using Source2Viewer.UI.Text;

namespace Tests.Viewer
{
    public class IconTest
    {
        private static SvgSource Create(string svg, bool hasOneColor = false) => new(() => new MemoryStream(Encoding.UTF8.GetBytes(svg)), hasOneColor);

        private static GlyphImage Rasterize(SvgSource source, int size) => source.Rasterize(new GlyphKey(source, Id: 0, size, Step: 0));

        [Test]
        public async Task EveryIconFileCanBeDrawn()
        {
            var assembly = typeof(AppIcons).Assembly;
            var files = assembly.GetManifestResourceNames().Where(static name => name.EndsWith(".svg", StringComparison.Ordinal)).ToArray();

            foreach (var file in files)
            {
                var image = Rasterize(new SvgSource(() => assembly.GetManifestResourceStream(file)!, hasOneColor: false), 24);
                await Assert.That(image.Pixels.Any(static value => value != 0)).IsTrue();
            }

            await Assert.That(files).Contains("Source2Viewer.Icons.Logo.svg");
        }

        // All tests share the theme
        [Test]
        [NotInParallel]
        public async Task LightFileIsOnlyForTheLightTheme()
        {
            const string Red = """<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 8 8"><rect width="8" height="8" fill="#f00"/></svg>""";
            const string Blue = """<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 8 8"><rect width="8" height="8" fill="#00f"/></svg>""";
            var icon = new Icon(static () => new MemoryStream(Encoding.UTF8.GetBytes(Red)), static () => new MemoryStream(Encoding.UTF8.GetBytes(Blue)));

            var light = Rasterize(icon.Picture, 1);
            Theme.Current = Theme.Dark;
            var dark = Rasterize(icon.Picture, 1);
            Theme.Current = Theme.Light;

            await Assert.That(string.Join(' ', light.Pixels)).IsEqualTo("0 0 255 255");
            await Assert.That(string.Join(' ', dark.Pixels)).IsEqualTo("255 0 0 255");
        }

        [Test]
        public async Task ColorsArePremultipliedAndOneColorKeepsOnlyTheCoverage()
        {
            const string Svg = """<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 8 8"><rect width="4" height="8" fill="#f00" fill-opacity="0.5"/></svg>""";

            var colors = Rasterize(Create(Svg), 2);
            var coverage = Rasterize(Create(Svg, hasOneColor: true), 2);

            await Assert.That(colors.HasColors).IsTrue();
            await Assert.That(string.Join(' ', colors.Pixels)).IsEqualTo("128 0 0 128 0 0 0 0 128 0 0 128 0 0 0 0");
            await Assert.That(coverage.HasColors).IsFalse();
            await Assert.That(string.Join(' ', coverage.Pixels)).IsEqualTo("128 0 128 0");
        }

        [Test]
        public async Task FileWithoutAPictureIsAnError()
        {
            await Assert.That(() => Create("no svg").Parse()).ThrowsException();
        }

        [Test]
        [Arguments(10, 1, 12)]
        [Arguments(20, 2, 22)]
        public async Task CrossHasSmoothLinesThatReachALittleFurther(int size, int lineWidth, int imageSize)
        {
            var image = CrossSource.Instance.Rasterize(new GlyphKey(CrossSource.Instance, (ushort)lineWidth, size, Step: 0));
            var middle = image.Pixels[imageSize * (imageSize / 2) + imageSize / 2];

            await Assert.That(image.Bounds.X).IsEqualTo(-1);
            await Assert.That(image.Bounds.Y).IsEqualTo(-1);
            await Assert.That(image.Bounds.Width).IsEqualTo(imageSize);
            await Assert.That(image.Bounds.Height).IsEqualTo(imageSize);
            await Assert.That(image.Pixels.Any(static value => value is > 0 and < 128)).IsTrue();
            await Assert.That(middle).IsGreaterThan((byte)200);
        }
    }
}
