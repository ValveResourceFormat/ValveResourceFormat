using System.Drawing;
using System.Threading.Tasks;
using SDL;
using ValveResourceFormat.App.Configuration;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace Tests.Viewer
{
    /// <summary>Tests of the controls that a button opens below it.</summary>
    [NotInParallel(nameof(Automation))]
    public sealed class PopoverTest : IDisposable
    {
        private static readonly string[] Items = ["First", "Second", "Third", "Fourth", "Fifth", "Sixth"];

        private readonly TestApp TestApp = new(new TestPlatform(), new Size(800, 400));

        private int Chosen;

        /// <summary>Number of clicks on the button below the popover.</summary>
        private int ClicksBehind;

        /// <summary>Whether the view builds the button that opens the popover.</summary>
        private bool HasOpener = true;

        private bool IsOpen => TestApp.FindEntry("Options", Role.Button).IsExpanded == true;

        public PopoverTest()
        {
            TestApp.ShowMainPage();
            TestApp.OpenTab("other");
            TestApp.OpenTab("a", ui =>
            {
                using (ui.Row())
                {
                    BuildOpener(ui);
                    ui.Button("Beside");
                }

                using (ui.Column(hasLargeSpacing: true))
                {
                    if (ui.Button("Behind"))
                    {
                        ClicksBehind++;
                    }
                }
            });
            TestApp.Focus("Behind");
            TestApp.Click("Options");
            TestApp.RunFrames();
        }

        public void Dispose() => TestApp.Dispose();

        private void BuildOpener(Ui ui)
        {
            if (HasOpener)
            {
                ui.NextHideOrder(1);
                ui.PopoverButton("Options", AppIcons.Icons["Filter"], number: 0, ui => ui.Dropdown("Items", ref Chosen, Items));
            }
        }

        private void RemoveOpener()
        {
            HasOpener = false;
            TestApp.Run(TestApp.Content.SetOutdated);
        }

        private void Click(string name, Role role)
        {
            var place = TestApp.FindEntry(name, role).Bounds;
            Click(new Point(place.X + place.Width / 2, place.Y + place.Height / 2));
        }

        /// <summary>Clicks long enough after the last click, so that both don't make a double click.</summary>
        private void Click(Point position)
        {
            TestApp.Input.Time += TimeSpan.FromSeconds(2);
            TestApp.Input.Click(position);
            TestApp.RunFrames();
        }

        [Test]
        public async Task ListReachesOutOfThePopover()
        {
            await Assert.That(TestApp.FocusedName).IsEqualTo("Items");
            TestApp.Type(SDL_Keycode.SDLK_SPACE);
            TestApp.RunFrames();

            // Escape closes only the list
            TestApp.Type(SDL_Keycode.SDLK_ESCAPE);
            await Assert.That(IsOpen).IsTrue();

            Click("Items", Role.Dropdown);
            var list = TestApp.FindEntry("Items", Role.ListBox);
            var place = list.GetRows(5, 1)[0].Bounds!.Value;
            await Assert.That(TestApp.FindEntry("Options", Role.Dialog).Bounds.Bottom).IsLessThan(place.Top);

            Click(new Point(place.X + 5, place.Y + 5));
            await Assert.That(Chosen).IsEqualTo(5);
            await Assert.That(IsOpen).IsTrue();
        }

        [Test]
        public async Task PressOutsideOnlyClosesThePopover()
        {
            var place = TestApp.FindEntry("Options", Role.Dialog).Bounds;

            // Empty space inside, in the padding
            Click(new Point(place.X + 2, place.Y + place.Height / 2));
            await Assert.That(IsOpen).IsTrue();

            Click("Options", Role.Button);
            await Assert.That(IsOpen).IsFalse();
            await Assert.That(TestApp.FocusedName).IsEqualTo("Behind");
            await Assert.That(ClicksBehind).IsEqualTo(0);
        }

        [Test]
        [Arguments("Escape")]
        [Arguments("other tab")]
        [Arguments("no button")]
        [Arguments("narrow window")]
        [Arguments("dialog")]
        public async Task PopoverClosesWithoutAPress(string way)
        {
            switch (way)
            {
                case "Escape":
                    TestApp.Type(SDL_Keycode.SDLK_ESCAPE);
                    break;

                case "other tab":
                    TestApp.Run(() => TestApp.App.ActiveTabs.Select(TestApp.OpenedTabs[0]));
                    break;

                case "no button":
                    RemoveOpener();
                    break;

                case "narrow window":
                    TestApp.Content.Build(new Size(60, 400), 1, TestApp.Input.Time);
                    await Assert.That(TestApp.Content.TopDialog).IsNull();
                    break;

                case "dialog":
                    TestApp.OpenDialog();
                    break;
            }

            TestApp.RunFrames();
            await Assert.That(TestApp.Content.Describe().Exists(static entry => entry is { Name: "Options", Role: Role.Dialog })).IsFalse();
            await Assert.That(TestApp.Content.TopDialog != null).IsEqualTo(way == "dialog");
        }
    }
}
