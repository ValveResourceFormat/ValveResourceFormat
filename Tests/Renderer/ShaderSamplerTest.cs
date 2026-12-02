using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using ValveResourceFormat.Renderer.Buffers;
using ValveResourceFormat.Renderer.Materials;
using ValveResourceFormat.Renderer.Shaders;

namespace Tests.Renderer
{
    [NotInParallel(nameof(ShaderRegistryTest))]
    public class ShaderSamplerTest
    {
        private string customShaderDirectory = null!;

        [Before(HookType.Test)]
        public void SetUp()
        {
            customShaderDirectory = Path.Combine(Path.GetTempPath(), "VrfSamplerShaders_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(customShaderDirectory);
            ShaderRegistry.AddShaderDirectory(customShaderDirectory);
        }

        [After(HookType.Test)]
        public void TearDown()
        {
            ShaderRegistry.Reset();
            Directory.Delete(customShaderDirectory, recursive: true);
        }

        private string Preprocess(string body, ShaderLoader.ParsedShaderData parsedData)
        {
            File.WriteAllText(Path.Combine(customShaderDirectory, "sampler_test.frag.slang"), "#version 460\n" + body);
            return new ShaderParser().PreprocessShader("sampler_test.frag.slang", parsedData);
        }

        [Test]
        public async Task SamplersReadTheirBindlessRow()
        {
            var parsedData = new ShaderLoader.ParsedShaderData();
            var source = Preprocess("""
                uniform sampler2D g_tColor; // SrgbRead(true) Sampler(UserConfig) RepresentativeTexture
                layout(binding = 3) uniform sampler3D inputVolume;
                uniform sampler2DArray g_tBRDFLookup;
                vec4 Fetch(sampler2D tex, vec2 uv) { return texture(tex, uv); }
                vec4 Pick(bool b, vec2 uv) { return b ? texture(g_tColor, uv) : Fetch(g_tColor, uv); }
                """, parsedData);

            var color = parsedData.Samplers["g_tColor"];

            using (Assert.Multiple())
            {
                await Assert.That(source).Contains("#define g_tColor ");
                await Assert.That(source).Contains("#define inputVolume ");
                await Assert.That(source).Contains("#define g_tBRDFLookup ");
                await Assert.That(source).DoesNotContain("uniform sampler");
                await Assert.That(source).DoesNotContain("binding = 3");

                await Assert.That(color.Type).IsEqualTo(BindlessSamplerType.Sampler2D);
                await Assert.That(color.SrgbRead && color.SamplerUserConfig).IsTrue();
                await Assert.That(parsedData.RepresentativeTexture).IsEqualTo("g_tColor");
                await Assert.That(color.ReservedSlot).IsNull();
                await Assert.That(parsedData.Samplers["g_tBRDFLookup"].ReservedSlot).IsEqualTo(ReservedTextureSlots.BRDFLookup);
                await Assert.That(parsedData.Extensions).Contains("#extension GL_ARB_bindless_texture : require");

                // Only material samplers take a Globals member, which starts on the default row of its type and name
                var colorDefault = BindlessTable.GetDefaultRow("g_tColor", BindlessSamplerType.Sampler2D).ToString(CultureInfo.InvariantCulture);
                var volumeDefault = BindlessTable.GetDefaultRow(BindlessSamplerType.Sampler3D).ToString(CultureInfo.InvariantCulture);
                await Assert.That(parsedData.GlobalsDeclarations.Count).IsEqualTo(2);
                await Assert.That(parsedData.GlobalsDeclarations).Contains(new GlobalsDeclaration("g_tColor_Slot", GlobalsType.Uint, colorDefault, SrgbRead: false));
                await Assert.That(parsedData.GlobalsDeclarations).Contains(new GlobalsDeclaration("inputVolume_Slot", GlobalsType.Uint, volumeDefault, SrgbRead: false));
            }
        }

        [Test]
        [Arguments("uniform sampler2D g_tColors[2];")]
        [Arguments("uniform usampler2D g_tIndices;")]
        [Arguments("uniform sampler2D g_tBRDFLookup;")]
        public async Task UnsupportedSamplerDeclarationsAreRejected(string body)
        {
            await Assert.That(() => Preprocess(body, new ShaderLoader.ParsedShaderData())).Throws<ShaderLoader.ShaderCompilerException>();
        }
    }
}
