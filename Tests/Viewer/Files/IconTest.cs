using System.Linq;
using System.Threading.Tasks;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.UI.Drawing;
using ValveResourceFormat.UI.Text;

namespace Tests.Viewer
{
    public class IconTest
    {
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
    }
}
