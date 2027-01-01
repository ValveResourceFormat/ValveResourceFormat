using System.Linq;
using System.Threading.Tasks;
using ValveResourceFormat.App.Viewers;

namespace Tests.Viewer
{
    /// <summary>Tests of the render modes that a view offers.</summary>
    public class RenderModeListTest
    {
        [Test]
        public async Task OnlyHeadersWithModesShowAndNoneIsFoundAsAMode()
        {
            // "Normals" is also the name of a header, which comes first
            var modes = new RenderModeList(new HashSet<string> { "Normals", "Tint" });

            var normals = modes.IndexOf("Normals");

            await Assert.That(modes.Names[normals]).IsEqualTo("Normals");
            await Assert.That(modes.Headers.Contains(normals)).IsFalse();
            await Assert.That(modes.Headers.Contains(normals - 1)).IsTrue();
            await Assert.That(modes.IndexOf("Material")).IsEqualTo(-1);
            await Assert.That(modes.IndexOf(RenderModeList.Default)).IsEqualTo(0);
            await Assert.That(modes.Names.Contains("Lighting")).IsFalse();
        }
    }
}
