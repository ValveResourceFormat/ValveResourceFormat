using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using SDL;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace Tests.Viewer
{
    /// <summary>Tests of the path whose folders can be clicked.</summary>
    public sealed class PathFieldTest : IDisposable
    {
        private static readonly string[] Names = ["package.vpk", "materials", "models", "weapons", "folder"];

        private readonly TestApp TestApp = new(new TestPlatform(), new Size(900, 300));

        /// <summary>Results in the order in which they came.</summary>
        private readonly List<string> Results = [];

        private ControlEntry Path => TestApp.FindEntry("Path", Role.TextField);

        /// <summary>Shows the path in a tab.</summary>
        /// <param name="width">Largest width of the path at 100% scale.</param>
        private void OpenPath(int width)
        {
            TestApp.ShowMainPage();
            TestApp.OpenTab("a", ui =>
            {
                ui.NextMaxWidth(width);
                var result = ui.PathField("Path", Names, "materials/models/weapons/folder/");

                if (result.Name is { } index)
                {
                    Results.Add(Names[index]);
                }

                if (result.Entered is { } path)
                {
                    Results.Add(path);
                }

                ui.Button("Other");
            });
        }

        public void Dispose() => TestApp.Dispose();

        /// <summary>Clicks each part from left to right once, and returns what came back.</summary>
        private string ClickAcross()
        {
            Results.Clear();
            var place = Path.Bounds;

            for (var x = place.Left + 6; x < place.Right - 6; x += 4)
            {
                TestApp.Input.Time += TimeSpan.FromSeconds(2);
                TestApp.Input.Click(new Point(x, place.Y + place.Height / 2));
                TestApp.RunFrame();

                // The space behind opens the field
                if (TestApp.FocusedName == "Edit path")
                {
                    TestApp.Type(SDL_Keycode.SDLK_ESCAPE);
                    Results.Add("edit");
                }
            }

            return string.Join(' ', Results.Distinct());
        }

        [Test]
        [Arguments(800, "package.vpk materials models weapons edit")]
        [Arguments(310, "package.vpk materials models weapons")]
        [Arguments(160, "weapons edit")]
        [Arguments(60, "weapons")]
        public async Task NamesThatDontFitGoFromTheMiddle(int width, string expected)
        {
            OpenPath(width);
            await Assert.That(ClickAcross()).IsEqualTo(expected);
        }

        [Test]
        public async Task KeysGoAlongTheNamesAndEditThePath()
        {
            OpenPath(800);
            TestApp.Focus("Path");
            TestApp.Type(SDL_Keycode.SDLK_RETURN);
            TestApp.Type(SDL_Keycode.SDLK_LEFT);
            TestApp.Type(SDL_Keycode.SDLK_RETURN);
            TestApp.Type(SDL_Keycode.SDLK_HOME);
            TestApp.Type(SDL_Keycode.SDLK_SPACE);
            await Assert.That(string.Join(' ', Results)).IsEqualTo("weapons package.vpk");
            Results.Clear();

            TestApp.Type(SDL_Keycode.SDLK_F4);
            TestApp.RunFrame();
            await Assert.That(TestApp.FocusedName).IsEqualTo("Edit path");
            TestApp.Type(SDL_Keycode.SDLK_ESCAPE);
            TestApp.RunFrame();
            await Assert.That(TestApp.FocusedName).IsEqualTo("Path");

            // The typed text replaces the whole path
            TestApp.Type(SDL_Keycode.SDLK_F4);
            TestApp.RunFrame();
            TestApp.Input.TypeText("other");
            TestApp.Type(SDL_Keycode.SDLK_RETURN);
            TestApp.RunFrame();
            await Assert.That(string.Join(' ', Results)).IsEqualTo("other");
            await Assert.That(TestApp.FocusedName).IsEqualTo("Path");

            TestApp.Type(SDL_Keycode.SDLK_F4);
            TestApp.RunFrame();
            TestApp.Type(SDL_Keycode.SDLK_TAB);
            TestApp.RunFrame();
            await Assert.That(TestApp.FocusedName).IsEqualTo("Other");
            await Assert.That(TestApp.Content.Describe().Exists(static entry => entry.Name == "Edit path")).IsFalse();
        }
    }
}
