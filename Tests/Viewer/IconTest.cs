using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.UI.Drawing;
using ValveResourceFormat.UI.Text;

namespace Tests.Viewer
{
    public class IconTest
    {
        private static SvgSource Create(string svg) => new(() => new MemoryStream(Encoding.UTF8.GetBytes(svg)));

        private static GlyphImage Rasterize(SvgSource source, int size) => source.Rasterize(new GlyphKey(source, Id: 0, size, Step: 0));

        [Test]
        public async Task EveryIconFileCanBeDrawn()
        {
            var assembly = typeof(AppIcons).Assembly;
            var files = assembly.GetManifestResourceNames().Where(static name => name.EndsWith(".svg", StringComparison.Ordinal)).ToArray();

            foreach (var file in files)
            {
                var image = Rasterize(new SvgSource(() => assembly.GetManifestResourceStream(file)!), 24);
                await Assert.That(image.Pixels.Any(static value => value != 0)).IsTrue();
            }

            await Assert.That(files).Contains("ValveResourceFormat.App.Icons.Logo.svg");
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

        // All tests share the theme
        [Test]
        [NotInParallel]
        [Arguments("Discord", "Discord")]
        [Arguments("Folder", "Folder")]
        [Arguments("txt", "AssetTypes.txt")]
        [Arguments("mp3", "AssetTypes.wav")]
        public async Task IconsOfTheAppHaveTheirLightFiles(string name, string file)
        {
            var icon = AppIcons.Icons.GetValueOrDefault(name) ?? AppIcons.ForExtension(name);

            var light = Rasterize(icon.Picture, 24).Pixels;
            Theme.Current = Theme.Dark;
            var dark = Rasterize(icon.Picture, 24).Pixels;
            Theme.Current = Theme.Light;

            var isLight = light.SequenceEqual(RasterizeFile($"{file}_light.svg"));
            var isDark = dark.SequenceEqual(RasterizeFile($"{file}.svg"));

            await Assert.That(isLight).IsTrue();
            await Assert.That(isDark).IsTrue();
            await Assert.That(light.SequenceEqual(dark)).IsFalse();

            static byte[] RasterizeFile(string file)
                => Rasterize(new SvgSource(() => typeof(AppIcons).Assembly.GetManifestResourceStream($"ValveResourceFormat.App.Icons.{file}")!), 24).Pixels;
        }

        [Test]
        public async Task LightFilesAreNoIconsOfTheirOwn()
        {
            await Assert.That(AppIcons.Icons.Keys.Any(static name => name.EndsWith("_light", StringComparison.Ordinal))).IsFalse();
            await Assert.That(AppIcons.ForExtension("txt_light")).IsSameReferenceAs(AppIcons.Icons["File"]);
        }

        [Test]
        public async Task ColorsArePremultiplied()
        {
            const string Svg = """<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 8 8"><rect width="4" height="8" fill="#f00" fill-opacity="0.5"/></svg>""";

            var image = Rasterize(Create(Svg), 2);

            await Assert.That(image.HasColors).IsTrue();
            await Assert.That(string.Join(' ', image.Pixels)).IsEqualTo("128 0 0 128 0 0 0 0 128 0 0 128 0 0 0 0");
        }

        [Test]
        [Arguments("vmdl_c", "mdl")]
        [Arguments("VMDL_C", "mdl")]
        [Arguments("Txt", "txt")]
        [Arguments("vcs", "vcs")]
        [Arguments("mp3", "wav")]
        [Arguments("vsndevts_c", "sndstck")]
        public async Task FileTypeIsFoundWithItsAliasesAndPrefixes(string extension, string expected)
        {
            await Assert.That(AppIcons.ForExtension(extension)).IsSameReferenceAs(AppIcons.ForExtension(expected));
            await Assert.That(AppIcons.ForExtension(extension)).IsNotSameReferenceAs(AppIcons.Icons["File"]);
        }

        [Test]
        [Arguments("")]
        [Arguments("v")]
        [Arguments("_c")]
        [Arguments("unknown")]
        public async Task UnknownFileTypeHasAnEmptyPage(string extension)
        {
            await Assert.That(AppIcons.ForExtension(extension)).IsSameReferenceAs(AppIcons.Icons["File"]);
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
