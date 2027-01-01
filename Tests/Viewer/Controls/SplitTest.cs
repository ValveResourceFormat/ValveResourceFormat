using System.Drawing;
using System.Threading.Tasks;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;
using static SDL.SDL_Keycode;

namespace Tests.Viewer
{
    /// <summary>Tests of a split with the panel at the right side, and at the top.</summary>
    public sealed class SplitTest : IDisposable
    {
        private const int WindowWidth = 400;
        private const int SplitterWidth = 4;

        private readonly TestApp TestApp = new(new TestPlatform(), new Size(WindowWidth, 200));

        private float PanelWidth = 100;

        private Control Splitter => TestApp.FindEntry("Side", Role.Separator).Control;

        public SplitTest()
        {
            TestApp.App.Windows[0].BuildContent = ui =>
            {
                using (ui.Split(panelSide: PanelSide.Right))
                {
                    using (ui.Panel("Side", ref PanelWidth, smallestWidth: 0))
                    {
                        ui.Button("In panel");
                    }

                    using (ui.SplitRest())
                    {
                        ui.Button("In rest");
                    }
                }
            };
            TestApp.RunFrames();
        }

        public void Dispose() => TestApp.Dispose();

        [Test]
        public async Task PanelAtTheRightFollowsTheSplitter()
        {
            await Assert.That(Splitter.Place.X).IsEqualTo(WindowWidth - 100 - SplitterWidth);
            await Assert.That(TestApp.Find("In rest").Place.X).IsEqualTo(0);
            await Assert.That(TestApp.Find("In panel").Place.X).IsEqualTo(WindowWidth - 100);

            var start = Splitter.Place.Location;
            TestApp.Input.MoveTo(start);
            TestApp.Input.Press();
            TestApp.Input.MoveTo(start - new Size(30, 0));
            TestApp.Input.Release();
            TestApp.RunFrame();
            await Assert.That(PanelWidth).IsEqualTo(130);

            TestApp.Run(() => TestApp.Content.Act(TestApp.FindEntry("Side", Role.Separator), ControlAction.Focus));
            TestApp.Type(SDLK_RIGHT);
            await Assert.That(PanelWidth).IsEqualTo(129);
            TestApp.Type(SDLK_END);
            await Assert.That(PanelWidth).IsEqualTo(0);

            TestApp.Run(() => TestApp.Content.Act(TestApp.FindEntry("Side", Role.Separator), ControlAction.Set, "0.5"));
            TestApp.RunFrame();
            await Assert.That(Splitter.Place.X).IsEqualTo(WindowWidth / 2);
        }

        [Test]
        public async Task PanelAtTheTopKeepsTheShare()
        {
            const int SplitterHeight = SplitterWidth;
            var share = 0.5;

            TestApp.Run(() => TestApp.App.Windows[0].BuildContent = ui =>
            {
                using (ui.Split(panelSide: PanelSide.Top))
                {
                    using (ui.PanelWithShare("Top", ref share))
                    {
                        ui.Button("In panel");
                    }

                    using (ui.SplitRest())
                    {
                        ui.Button("In rest");
                    }
                }
            });
            TestApp.RunFrame();

            Rectangle GetPlace() => TestApp.FindEntry("Top", Role.Separator).Control.Place;
            await Assert.That(GetPlace()).IsEqualTo(new Rectangle(0, 100, WindowWidth, SplitterHeight));
            await Assert.That(TestApp.Find("In rest").Place.Y).IsEqualTo(100 + SplitterHeight);

            TestApp.Input.MoveTo(new Point(50, 101));
            TestApp.Input.Press();
            TestApp.Input.MoveTo(new Point(80, 51));
            TestApp.Input.Release();
            TestApp.RunFrame();
            await Assert.That(share).IsEqualTo(0.25);

            TestApp.Window.RequestFrame(new Size(WindowWidth, 100), 1);
            TestApp.RunFrame();
            await Assert.That(GetPlace().Y).IsEqualTo(25);

            // The smallest size of both sides
            TestApp.Run(() => TestApp.Content.Act(TestApp.FindEntry("Top", Role.Separator), ControlAction.Focus));
            TestApp.Type(SDLK_DOWN);
            await Assert.That(GetPlace().Y).IsEqualTo(26);
            TestApp.Type(SDLK_RIGHT);
            await Assert.That(GetPlace().Y).IsEqualTo(26);
            TestApp.Type(SDLK_END);
            await Assert.That(GetPlace().Y).IsEqualTo(100 - 25 - SplitterHeight);
        }
    }
}
