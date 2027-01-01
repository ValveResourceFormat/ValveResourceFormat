#if DEBUG
using System.IO;
using System.Threading.Tasks;
using Tests.Renderer;
using ValveResourceFormat.Renderer.Shaders;

namespace Tests.Viewer
{
    /// <summary>Test of which shaders a viewer compiles again after a change of their files.</summary>
    [NotInParallel(nameof(ShaderRegistryTest))]
    public sealed class ShaderReloadTest : IDisposable
    {
        private const string Include = "common/reload_part.slang";

        private readonly string Folder = Path.Combine(Path.GetTempPath(), "VrfReloadedShaders_" + Guid.NewGuid().ToString("N"));

        public ShaderReloadTest()
        {
            Directory.CreateDirectory(Path.Combine(Folder, "common"));
            Write("reload_test.vert.slang", $"#version 460\n#include \"{Include}\"\nvoid main() {{}}");
            Write("reload_test.frag.slang", "#version 460\n#define F_ALPHA_TEST 0\nvoid main() {}");
            Write(Include, "#version 460\n");
            ShaderRegistry.AddShaderDirectory(Folder);
        }

        public void Dispose()
        {
            ShaderRegistry.Reset();
            Directory.Delete(Folder, recursive: true);
        }

        private void Write(string name, string source) => File.WriteAllText(Path.Combine(Folder, name), source);

        /// <summary>Reloads the shaders made from a changed file, or fails with the error of a file.</summary>
        /// <returns>Whether the shader was compiled again.</returns>
        private static Task<bool> Reload(TestViewer viewer, string changedFile) => viewer.Queue.Run(() =>
        {
            var shader = viewer.Context.ShaderLoader.LoadShader("reload_test");
            var program = shader.Program;
            viewer.Context.ShaderLoader.ReloadAllShaders(new HashSet<string> { changedFile });
            return shader.Program != program;
        });

        [Test]
        public async Task ViewerReloadsUntilItHasTheNewText()
        {
            var platform = new TestPlatform();
            var first = TestViewer.Create(platform);
            var second = TestViewer.Create(platform);
            first.Start();
            second.Start();

            await Assert.That(await Reload(first, "common/other.slang")).IsFalse();
            await Assert.That(await Reload(second, "common/other.slang")).IsFalse();

            // The first viewer has read the changed file already when the second one reloads
            await Assert.That(await Reload(first, Include)).IsTrue();
            await Assert.That(await Reload(second, Include)).IsTrue();

            // A file that can't be read changes nothing, and any later reload tries it again
            var shader = await first.Queue.Run(() => first.Context.ShaderLoader.LoadShader("reload_test"));
            Write(Include, "no version");
            await Assert.That(async () => await Reload(first, Include)).Throws<ShaderLoader.ShaderCompilerException>();
            await Assert.That(async () => await Reload(first, "common/other.slang")).Throws<ShaderLoader.ShaderCompilerException>();

            // The view still draws, and can need another variant for it
            await Assert.That(await first.Queue.Run(() => shader.WithAlphaTest(true))).IsNotSameReferenceAs(shader);

            Write(Include, "#version 460\n");
            await Assert.That(await Reload(first, "common/other.slang")).IsTrue();
            await Assert.That(await Reload(first, "common/other.slang")).IsFalse();

            await Task.WhenAll(first.CloseAsync(), second.CloseAsync());
        }
    }
}
#endif
