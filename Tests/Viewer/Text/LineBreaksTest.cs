using System.Text;
using System.Threading.Tasks;
using ValveResourceFormat.UI.Text;

namespace Tests.Viewer
{
    public class LineBreaksTest
    {
        // Each | is a place where the line may break
        [Test]
        [Arguments("one |two")]
        [Arguments("two  |spaces |stay ")]
        [Arguments("materials/|de_inferno/|brick_01.vmat_c")]
        [Arguments(@"C:\|models\|chicken.vmdl_c")]
        [Arguments("well-|known")]
        [Arguments("--mcp |-5 |x")]
        [Arguments("https://s2v.app/|docs")]
        [Arguments("10\u00A0km")]
        [Arguments("日|本|語、|で|す。")]
        [Arguments("「日|本」|と|カー|ド")]
        [Arguments("vmat|の|色")]
        [Arguments("𠀀|𠀁|a")]
        public async Task LineBreaksBetweenWords(string expected)
        {
            var text = expected.Replace("|", "", StringComparison.Ordinal);
            var marked = new StringBuilder();
            marked.Append(text[0]);

            for (var i = 1; i < text.Length; i++)
            {
                if (LineBreaks.IsAllowed(text, i))
                {
                    marked.Append('|');
                }

                marked.Append(text[i]);
            }

            await Assert.That(marked.ToString()).IsEqualTo(expected);
        }
    }
}
