using System.Drawing;
using System.Threading.Tasks;
using ValveResourceFormat.App.Viewers;
using ValveResourceFormat.CompiledShader;

namespace Tests.Viewer
{
    /// <summary>Tests of the rows for the parameters of a material.</summary>
    public class MaterialParametersTest
    {
        [Test]
        [Arguments("F_TINT_ID", "TINT ID")]
        [Arguments("g_flModelTintAmount", "Model Tint Amount")]
        [Arguments("g_vNormalXform_1", "Normal Xform 1")]
        [Arguments("g_bNPRBounceDiffuse", "NPRBounce Diffuse")]
        [Arguments("Patch0Offset", "Patch0Offset")]
        public async Task NameLosesThePrefixAndGetsSpaces(string name, string expected)
        {
            await Assert.That(MaterialParameter.GetDisplayName(name)).IsEqualTo(expected);
        }

        [Test]
        public async Task NamesFollowHeadingGroupAndVariable()
        {
            var groups = new Dictionary<string, UiGroup>
            {
                ["g_flWithoutHeading"] = new(),
                ["g_flFog"] = new("fog"),
                ["g_flSecondVariable"] = new("Color", 1, "a", 2, variableOrder: 2),
                ["g_nb"] = new("Color", 1, "a", 2, variableOrder: 1),
                ["g_nC"] = new("Color", 1, "a", 2, variableOrder: 1),
                ["g_flFirstGroupOrder"] = new("Color", 1, "a", 1, variableOrder: 9),
                ["g_flSecondGroup"] = new("Color", 1, "B", 0),
                ["g_flFirstHeadingOrder"] = new("Color", 0, "z", 9),
                ["g_flMaterial"] = new("Material"),
            };

            string[] names = [.. groups.Keys, "g_vUnknown", "F_UNKNOWN"];
            var sorted = MaterialParameters.Sort(names, name => groups.TryGetValue(name, out var group) ? group : null);

            await Assert.That(string.Join(' ', sorted)).IsEqualTo(
                "F_UNKNOWN g_vUnknown g_flWithoutHeading "
                + "g_flFirstHeadingOrder g_flFirstGroupOrder g_nb g_nC g_flSecondVariable g_flSecondGroup "
                + "g_flFog g_flMaterial");
        }

        [Test]
        [Arguments(-2f, 4f, -2f, 4f)]
        [Arguments(-1e9f, 1e9f, 0f, 1f)]
        [Arguments(0f, 1e9f, 0f, 1e9f)]
        [Arguments(1f, 1f, 0f, 1f)]
        [Arguments(float.MinValue, float.MaxValue, 0f, 1f)]
        public async Task SliderHasUsableLimits(float min, float max, float expectedMin, float expectedMax)
        {
            await Assert.That(MaterialParameter.GetSliderRange(min, max)).IsEqualTo((expectedMin, expectedMax));
        }

        [Test]
        public async Task ColorOfTheDialogStaysExact()
        {
            for (var channel = 0; channel <= byte.MaxValue; channel++)
            {
                var color = Color.FromArgb(channel, channel, channel);
                var value = new Vector4(MaterialParameter.ToVector(color), 0);

                await Assert.That(MaterialParameter.ToColor(value)).IsEqualTo(color);
            }
        }

        [Test]
        public async Task ColorBeyondTheLimitsIsCut()
        {
            await Assert.That(MaterialParameter.ToColor(new Vector4(2f, -1f, 0.999f, 0.5f))).IsEqualTo(Color.FromArgb(255, 0, 254));
        }
    }
}
