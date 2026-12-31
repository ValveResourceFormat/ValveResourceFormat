using System.Drawing;
using System.Threading.Tasks;
using SDL;
using ValveResourceFormat.App.Configuration;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;
using static SDL.SDL_Keycode;

namespace Tests.Viewer
{
    /// <summary>Tests of the panels with buttons over the picture of a view.</summary>
    [NotInParallel(nameof(Automation))]
    public sealed class ToolbarTest : IDisposable
    {
        private static readonly string[] Modes = ["Default", "Header", "Normals"];
        private static readonly HashSet<int> Headers = [1];

        private readonly TestApp TestApp = new(new TestPlatform(), new Size(600, 300));
        private readonly TestViewport Viewport = new();

        private bool IsOn;
        private bool IsWalking;
        private int Mode;

        private TestInput Input => TestApp.Input;

        public ToolbarTest()
        {
            TestApp.App.Windows[0].BuildContent = Build;
            TestApp.RunFrame();
        }

        public void Dispose() => TestApp.Dispose();

        private void Build(Ui ui)
        {
            using (ui.Column())
            {
                ui.Button("Outside");

                using (ui.Stack())
                {
                    using (ui.Toolbar())
                    {
                        using (ui.ToolbarPanel(ToolbarSide.Left))
                        {
                            ui.ToggleButton("Tools", ref IsOn);
                        }

                        using (ui.ToolbarPanel(ToolbarSide.Middle))
                        {
                            ui.ToggleButton("A", ref IsWalking);
                            ui.IconButton("B", AppIcons.Icons["RendererStop"]);
                        }

                        using (ui.ToolbarPanel(ToolbarSide.Right))
                        {
                            ui.Dropdown("Mode", ref Mode, Modes, Headers);
                        }
                    }

                    ui.NextIsMain();
                    ui.Viewport("Picture", Viewport);
                }
            }
        }

        private Rectangle GetPlace(string name) => TestApp.Find(name).Place;

        [Test]
        public async Task PanelsKeepThePressAndThePictureKeepsTheDrag()
        {
            Input.Click(TestApp.Find("Outside"));

            // Between the two buttons of a panel
            var button = GetPlace("A");
            Input.Click(new Point(button.Right + 1, button.Y + button.Height / 2));
            TestApp.RunFrame();
            var focusAfterPanel = TestApp.FocusedName;

            Input.Click(TestApp.Find("Tools"));
            TestApp.Click("B");
            var focusAfterButtons = TestApp.FocusedName;

            // Between two panels
            Input.MoveTo(new Point(GetPlace("Tools").Right + 40, button.Y));
            Input.Press();
            Input.MoveTo(TestApp.Find("A"));
            Input.Release();
            TestApp.RunFrame();

            await Assert.That(focusAfterPanel).IsEqualTo("Outside");
            await Assert.That(focusAfterButtons).IsEqualTo("Outside");
            await Assert.That(IsOn).IsTrue();
            await Assert.That(IsWalking).IsFalse();
            await Assert.That(TestApp.FocusedName).IsEqualTo("Picture");
        }

        [Test]
        [Arguments(SDLK_ESCAPE, 0)]
        [Arguments(SDLK_RETURN, 2)]
        [Arguments(SDLK_TAB, 2)]
        public async Task ClosedListGivesTheFocusToThePicture(SDL_Keycode key, int expectedMode)
        {
            Input.Click(TestApp.FindEntry("Mode", Role.Dropdown).Control);
            Input.Type(SDLK_DOWN);
            TestApp.Type(key);

            await Assert.That(TestApp.FocusedName).IsEqualTo("Picture");
            await Assert.That(Mode).IsEqualTo(expectedMode);
        }
    }
}
