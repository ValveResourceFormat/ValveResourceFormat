using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using ValvePak;
using ValveResourceFormat.App.Configuration;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.IO;
using ValveResourceFormat.UI.Core;
using static SDL.SDL_Keycode;

namespace Tests.Viewer
{
    /// <summary>Tests of the view of a compiled shader, with copies of the test files.</summary>
    [NotInParallel([nameof(Settings), nameof(Automation)])]
    public sealed class ShaderViewTest : IDisposable
    {
        private const string ShaderName = "vcs64_error_pcgl_40";

        private readonly string Folder = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, $"{nameof(ShaderViewTest)}-{Guid.NewGuid()}")).FullName;

        private readonly TestApp TestApp = new(new TestPlatform(), new Size(900, 700));

        private string PixelShader => Path.Combine(Folder, $"{ShaderName}_ps.vcs");

        private Application App => TestApp.App;

        private ControlEntry Tree => TestApp.Content.Describe().Find(static entry => entry.Role == Role.Tree)!;

        private string Text => string.Join('\n', TestApp.FindEntry("Text", Role.TextField).GetRows(0, 20).Select(static row => row.Text));

        public ShaderViewTest()
        {
            foreach (var path in Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "Files", "Shaders"), $"{ShaderName}_*"))
            {
                File.Copy(path, Path.Combine(Folder, Path.GetFileName(path)));
            }

            TestApp.ShowMainPage();
        }

        public void Dispose()
        {
            Settings.Change(static _ => new AppConfig());
            TestApp.CloseTabs();
            TestApp.Dispose();
            Directory.Delete(Folder, recursive: true);
        }

        private RowEntry FindRow(string text) => Tree.GetRows(0, Tree.Total).Single(row => row.Text == text);

        private void ClickRow(string text)
        {
            var place = FindRow(text).Bounds!.Value;
            TestApp.Input.Click(new Point(place.Right - 10, place.Y + place.Height / 2));
            TestApp.WaitForJobs();
        }

        /// <summary>Throws while a file of the shader is still open.</summary>
        private void OpenFilesAlone()
        {
            foreach (var path in Directory.GetFiles(Folder))
            {
                File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None).Dispose();
            }
        }

        [Test]
        public async Task TextFollowsTheSelectedRow()
        {
            TestApp.OpenFile(PixelShader);
            var first = Text;
            var selected = Tree.Value;
            var focused = TestApp.FocusedName;

            ClickRow("ps.vcs");
            var program = Text;

            // A key shows the text of the static combo, and leaves the row closed
            TestApp.Type(SDLK_DOWN);
            TestApp.WaitForJobs();
            var combo = Text;
            var isOpen = FindRow(Tree.Value!).IsExpanded;

            TestApp.Type(SDLK_RIGHT);
            TestApp.WaitForJobs();
            TestApp.Type(SDLK_RIGHT);
            TestApp.WaitForJobs();
            var file = Text;

            // The closed row has taken the selection
            TestApp.Run(() => TestApp.Content.Act(Tree, ControlAction.Collapse, row: FindRow("ps.vcs").Index));
            TestApp.WaitForJobs();
            var folded = Text;

            TestApp.CloseTabs();
            OpenFilesAlone();

            await Assert.That(selected).IsEqualTo($"{ShaderName}.vfx");
            await Assert.That(focused).IsEqualTo("Shader files");
            await Assert.That(first).Contains("Reconstructed with");
            await Assert.That(program).Contains("Showing PixelShader");
            await Assert.That(combo).Contains("PARENT STATIC COMBO");
            await Assert.That(isOpen).IsFalse();
            await Assert.That(file).Contains("#version");
            await Assert.That(folded).IsEqualTo(program);
        }

        /// <summary>A package is searched only for files that end in ".vcs".</summary>
        [Test]
        [Arguments(ShaderName, $"{ShaderName}.vfx features.vcs vs.vcs")]
        [Arguments("other_pcgl_40", $"{ShaderName}.vfx")]
        public async Task OpenedFileWithAnotherEndingIsMissingInTheTree(string otherName, string expected)
        {
            TestApp.OpenFile(WritePackage(otherName));

            await Assert.That(App.ActiveTab.Error).IsNull();
            await Assert.That(string.Join(' ', Tree.GetRows(0, Tree.Total).Select(static row => row.Text))).IsEqualTo(expected);
            await Assert.That(Tree.Value).IsEqualTo($"{ShaderName}.vfx");
        }

        /// <summary>Writes a package in which the pixel shader ends in ".bin".</summary>
        /// <param name="otherName">Name of the shader that the other programs belong to.</param>
        /// <returns>Link to the pixel shader.</returns>
        private string WritePackage(string otherName)
        {
            var path = Path.Combine(Folder, "test.vpk");
            using var package = new Package();
            package.AddFile($"{ShaderName}_ps.bin", File.ReadAllBytes(PixelShader));
            package.AddFile($"{otherName}_vs.vcs", File.ReadAllBytes(Path.Combine(Folder, $"{ShaderName}_vs.vcs")));
            package.AddFile($"{otherName}_features.vcs", File.ReadAllBytes(Path.Combine(Folder, $"{ShaderName}_features.vcs")));
            package.Write(path);

            // Ends the search for the game in this folder, or the link would mount an installed one
            File.WriteAllText(Path.Combine(Folder, "gameinfo.gi"), "\"GameInfo\" { }");
            return VpkLink.Create([path, $"{ShaderName}_ps.bin"]);
        }
    }
}
