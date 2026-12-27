using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using SDL;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace Tests.Viewer
{
    /// <summary>Tests of the tooltip, from an event of SDL to the text and place in the window.</summary>
    public sealed class TooltipTest : IDisposable
    {
        private const string LongText = "Text that is much too long for the button";

        private static readonly Size WindowSize = new(400, 300);
        private static readonly TimeSpan Delay = TimeSpan.FromSeconds(0.4);

        private readonly TestPlatform Platform = new();
        private readonly TestApp TestApp;

        /// <summary>Builder of the window, set in each build.</summary>
        private Ui? Ui;

        private TimeSpan Time = TimeSpan.FromSeconds(100);

        private TestInput Input => TestApp.Input;

        private UiWindow Content => TestApp.App.Windows[0].Content;

        private Tooltip Tooltip => Ui!.Layers.Tooltip;

        /// <summary>Text of the tooltip, or "None" while no tooltip shows.</summary>
        private string Shown => Tooltip.IsShown ? Tooltip.Owner!.TooltipText : "None";

        public TooltipTest()
        {
            TestApp = new TestApp(Platform, WindowSize);
        }

        public void Dispose() => TestApp.Dispose();

        private void Show(Action<Ui> build)
        {
            TestApp.App.Windows[0].BuildContent = ui =>
            {
                Ui = ui;
                build(ui);
            };

            RunFrame();
        }

        /// <summary>Shows two buttons beside each other whose texts are cut, and one whose text fits.</summary>
        private void ShowButtons() => Show(static ui =>
        {
            using (ui.Row(hasSpacing: true))
            {
                ui.NextMaxWidth(80);
                ui.Button($"First. {LongText}");
                ui.NextMaxWidth(80);
                ui.Button($"Second. {LongText}");
                ui.Button("Fits");
            }
        });

        private void RunFrame() => TestApp.RunFrame(Time);

        /// <summary>Runs a frame after some time without input.</summary>
        private void Wait(TimeSpan time)
        {
            Time += time;
            RunFrame();
        }

        private Control Find(string start) => Content.Describe().First(entry => entry.Name.StartsWith(start, StringComparison.Ordinal)).Control;

        private void MoveTo(string start)
        {
            Input.MoveTo(Find(start));
            RunFrame();
        }

        /// <summary>Moves the pointer to a button of the system, which the platform reports and not SDL.</summary>
        private void MoveToSystemButton(string name)
        {
            TestApp.Window.AddInput(new InputEvent { Kind = InputKind.PointerMoved, Position = Find(name).Place.Location + new Size(5, 5) });
            RunFrame();
        }

        /// <summary>Moves the pointer to a control, and waits until the tooltip shows.</summary>
        private void RestOn(string start)
        {
            MoveTo(start);
            Wait(Delay);
        }

        [Test]
        public async Task ShowsAfterTheDelayAndStays()
        {
            ShowButtons();
            MoveTo("First");
            var wakeTime = Content.WakeTime;
            Wait(Delay / 2);

            // A move inside of the button doesn't start the delay again
            Input.MoveTo(Find("First").Place.Location + new Size(10, 10));
            RunFrame();
            Wait(Delay / 2 - TimeSpan.FromMilliseconds(1));
            var before = Shown;

            Wait(TimeSpan.FromMilliseconds(1));
            var after = Shown;
            Wait(TimeSpan.FromMinutes(1));

            await Assert.That(wakeTime).IsEqualTo(TimeSpan.FromSeconds(100) + Delay);
            await Assert.That(before).IsEqualTo("None");
            await Assert.That(after).IsEqualTo($"First. {LongText}");
            await Assert.That(Shown).IsEqualTo(after);

            // Nothing is drawn while the pointer rests
            await Assert.That(Content.WakeTime).IsNull();
        }

        [Test]
        public async Task NeighbourShowsAtOnceAlsoBehindAGap()
        {
            ShowButtons();
            RestOn("First");
            MoveTo("Second");
            var beside = Shown;

            Input.MoveTo(new Point(200, 200));
            RunFrame();
            var gap = Shown;
            Wait(Delay / 2);
            MoveTo("First");
            var behindGap = Shown;

            Input.MoveTo(new Point(200, 200));
            RunFrame();
            Wait(Delay);
            MoveTo("First");

            await Assert.That(beside).IsEqualTo($"Second. {LongText}");
            await Assert.That(gap).IsEqualTo("None");
            await Assert.That(behindGap).IsEqualTo($"First. {LongText}");
            await Assert.That(Shown).IsEqualTo("None");
        }

        [Test]
        public async Task TextThatFitsHasNone()
        {
            ShowButtons();
            RestOn("First");
            MoveTo("Fits");
            Wait(Delay);

            await Assert.That(Shown).IsEqualTo("None");
        }

        [Test]
        public async Task EachCutTextHasOneWithoutTheHelpOfTheView()
        {
            var width = 60;

            Show(ui =>
            {
                ui.NextMaxWidth(width);

                using (ui.Column())
                {
                    ui.Label("Label that is too long");
                    ui.Label($"Formatted label of {60} pixels");
                    ui.NextMaxWidth(width);
                    ui.Label("Wrapped with a wooooooooooooooord", wraps: true);
                }
            });

            RestOn("Label");
            var label = Shown;
            MoveTo("Formatted");
            var formatted = Shown;
            MoveTo("Wrapped");
            var wrapped = Shown;

            // The same text without a cut
            width = 390;
            Content.SetOutdated();
            RunFrame();
            RunFrame();

            await Assert.That(label).IsEqualTo("Label that is too long");
            await Assert.That(formatted).IsEqualTo("Formatted label of 60 pixels");
            await Assert.That(wrapped).IsEqualTo("Wrapped with a wooooooooooooooord");
            await Assert.That(Shown).IsEqualTo("None");
        }

        [Test]
        [Arguments("leave")]
        [Arguments("press")]
        [Arguments("wheel")]
        [Arguments("key")]
        [Arguments("other window")]
        public async Task InputHidesUntilThePointerWasElsewhere(string input)
        {
            ShowButtons();
            RestOn("First");
            var before = Shown;

            switch (input)
            {
                case "leave":
                    Input.Send(SDL_EventType.SDL_EVENT_WINDOW_MOUSE_LEAVE);
                    break;

                case "press":
                    Input.Press();
                    break;

                case "wheel":
                    Input.TurnWheel(-1);
                    break;

                case "key":
                    Input.Type(SDL_Keycode.SDLK_A);
                    break;

                case "other window":
                    Input.Send(SDL_EventType.SDL_EVENT_WINDOW_FOCUS_LOST);
                    break;
            }

            RunFrame();
            var hidden = Shown;
            Input.Release();
            Wait(Delay * 2);
            var later = Shown;

            Input.MoveTo(new Point(200, 200));
            RunFrame();
            Wait(Delay);
            RestOn("First");

            await Assert.That(before).IsEqualTo($"First. {LongText}");
            await Assert.That(hidden).IsEqualTo("None");
            await Assert.That(later).IsEqualTo("None");
            await Assert.That(Shown).IsEqualTo(before);
        }

        [Test]
        [Arguments(true)]
        [Arguments(false)]
        public async Task GoesWithTheControl(bool byFocus)
        {
            var isShown = true;

            Show(ui =>
            {
                ui.NextMaxWidth(80);

                if (isShown)
                {
                    ui.Button(LongText);
                }
            });

            if (byFocus)
            {
                Input.Type(SDL_Keycode.SDLK_TAB);
                RunFrame();
                Wait(Delay);
            }
            else
            {
                RestOn(LongText);
            }

            var before = Shown;
            isShown = false;
            Content.SetOutdated();
            RunFrame();

            await Assert.That(before).IsEqualTo(LongText);
            await Assert.That(Shown).IsEqualTo("None");
        }

        [Test]
        public async Task FocusByKeyShowsItBelowTheControl()
        {
            ShowButtons();
            Input.Type(SDL_Keycode.SDLK_TAB);
            RunFrame();
            var before = Shown;
            Wait(Delay);
            var after = Shown;
            var place = Tooltip.Place;

            // A click gives the focus without a tooltip
            Input.Click(Find("Second"));
            RunFrame();
            Wait(Delay);

            await Assert.That(before).IsEqualTo("None");
            await Assert.That(after).IsEqualTo($"First. {LongText}");
            await Assert.That(place.Left).IsEqualTo(Find("First").Place.Left);
            await Assert.That(place.Top).IsGreaterThanOrEqualTo(Find("First").Place.Bottom);
            await Assert.That(Shown).IsEqualTo("None");
        }

        [Test]
        public async Task GoesWhenTheFocusMovesWithoutAKey()
        {
            var text = "";

            var page = new Page(ui =>
            {
                ui.NextMaxWidth(80);
                ui.Button(LongText);
                ui.NextIsMain();
                ui.TextField("Field", ref text);
            });

            Show(ui => ui.BuildPage(page));
            Input.Type(SDL_Keycode.SDLK_TAB);
            RunFrame();
            Wait(Delay);
            var before = Shown;

            page.FocusMain();
            Content.SetOutdated();
            RunFrame();
            var after = Shown;
            Wait(Delay);

            await Assert.That(before).IsEqualTo(LongText);
            await Assert.That(Find("Field").IsFocused).IsTrue();
            await Assert.That(after).IsEqualTo("None");
            await Assert.That(Shown).IsEqualTo("None");
        }

        [Test]
        public async Task FocusedControlOutOfViewShowsNone()
        {
            var text = "";

            Show(ui =>
            {
                using (ui.Scroll("Area"))
                {
                    ui.Add<TestBox>(Role.Icon, "Box", nameof(TooltipTest), 1).SetSize(50, 150);
                    ui.TextField("Field", ref text);
                }
            });

            Input.Type(SDL_Keycode.SDLK_TAB);
            RunFrame();
            Wait(Delay);
            var before = Shown;

            TestApp.Window.RequestFrame(new Size(400, 100), 1);
            RunFrame();

            await Assert.That(before).IsEqualTo("Field");
            await Assert.That(Shown).IsEqualTo("None");
        }

        [Test]
        public async Task PointerInsideOfADisabledControlDoesNotStartTheDelayAgain()
        {
            Show(static ui =>
            {
                using (ui.Disable(true, "The reason"))
                {
                    using (ui.Row())
                    {
                        ui.TitleBarButton(AppIcons.ForExtension("txt"), "Button");
                    }

                    ui.Label("Label");
                }
            });

            var button = Find("Button");
            Input.MoveTo(button.Place.Location + new Size(2, 2));
            RunFrame();
            Wait(Delay / 2);
            Input.MoveTo(button);
            RunFrame();
            Wait(Delay / 2);
            var reason = Shown;
            MoveTo("Label");

            await Assert.That(reason).IsEqualTo("The reason");
            await Assert.That(Shown).IsEqualTo("None");
        }

        [Test]
        public async Task DisabledControlShowsTheReasonOrTheCutText()
        {
            Show(static ui =>
            {
                using (ui.Disable(true, "The reason"))
                {
                    ui.Button("Reason");
                }

                using (ui.Disable(true))
                {
                    ui.NextMaxWidth(80);
                    ui.Button(LongText);
                }

                using (ui.Disable(false, "Not shown"))
                {
                    ui.Button("Enabled");
                }
            });

            RestOn("Reason");
            var reason = Shown;
            MoveTo(LongText);
            var cut = Shown;
            MoveTo("Enabled");

            await Assert.That(reason).IsEqualTo("The reason");
            await Assert.That(cut).IsEqualTo(LongText);
            await Assert.That(Shown).IsEqualTo("None");
        }

        [Test]
        [Arguments("Start", "Start")]
        [Arguments("Start", "Center")]
        [Arguments("Start", "End")]
        [Arguments("Center", "Center")]
        [Arguments("End", "Start")]
        [Arguments("End", "Center")]
        [Arguments("End", "End")]
        public async Task StaysInTheWindowAndBesideThePointer(string alignX, string alignY)
        {
            Show(ui =>
            {
                var style = new LayoutStyle { Width = Sizing.Grow, Height = Sizing.Grow, AlignX = Enum.Parse<Alignment>(alignX), AlignY = Enum.Parse<Alignment>(alignY) };

                using (ui.OpenContainer(style, nameof(TooltipTest), 1))
                {
                    ui.NextMaxWidth(80);
                    ui.Button(LongText);
                }
            });

            RestOn(LongText);
            var pointer = Ui!.Pointer!.Value;
            var place = Tooltip.Place;

            await Assert.That(new Rectangle(Point.Empty, WindowSize).Contains(place)).IsTrue();
            await Assert.That(place.IntersectsWith(new Rectangle(pointer, new Size(1, 20)))).IsFalse();
        }

        [Test]
        public async Task DistanceToThePointerFollowsTheScale()
        {
            TestApp.Window.RequestFrame(WindowSize, 1.5f);
            Show(static ui => ui.Add<HighBox>(Role.Icon, "High", nameof(TooltipTest), 1));
            Input.MoveTo(new Point(10, 10));
            RunFrame();
            Wait(Delay);

            await Assert.That(Tooltip.Place.Location).IsEqualTo(new Point(10, 40));
        }

        [Test]
        public async Task PointerThatReachesTheTooltipMovesIt()
        {
            Show(static ui => ui.Add<HighBox>(Role.Icon, "High", nameof(TooltipTest), 1));

            Input.MoveTo(new Point(10, 10));
            RunFrame();
            Wait(Delay);
            var first = Tooltip.Place;

            Input.MoveTo(new Point(12, 9));
            RunFrame();
            var resting = Tooltip.Place;

            Input.MoveTo(new Point(15, first.Top + 5));
            RunFrame();

            await Assert.That(first.Top).IsEqualTo(30);
            await Assert.That(resting).IsEqualTo(first);
            await Assert.That(Tooltip.Place.Top).IsEqualTo(first.Top + 25);
        }

        /// <summary>Control over a large part of the window that shows no name.</summary>
        private sealed class HighBox : Control
        {
            protected override string HiddenText => Name;

            public override Measurement Measure(int width) => new(100, 200);
        }

        [Test]
        public async Task LongTextWrapsAndAPathBreaksAtSeparators()
        {
            var path = string.Join('/', Enumerable.Repeat("materials", 20));

            Show(ui =>
            {
                using (ui.Disable(true, path))
                {
                    ui.Button("Path");
                }
            });

            RestOn("Path");
            var place = Tooltip.Place;
            var lineHeight = TestApp.App.Fonts.GetLineHeight(new Scale(1).ToFontPixels(Theme.GetFontSize(TextSize.Small)));

            await Assert.That(place.Width).IsLessThanOrEqualTo(WindowSize.Width);
            await Assert.That(place.Height).IsGreaterThan(lineHeight * 3);
            await Assert.That(Tooltip.IsCut).IsFalse();
        }

        [Test]
        public async Task OpenMenuHidesTheTooltipBehind()
        {
            var text = "text";

            Show(ui =>
            {
                ui.NextMaxWidth(80);
                ui.Button(LongText);
                ui.TextField("Field", ref text);
            });

            RestOn("Field");
            var before = Shown;
            Input.Press(SDLButton.SDL_BUTTON_RIGHT);
            Input.Release(SDLButton.SDL_BUTTON_RIGHT);
            RunFrame();
            var opened = Shown;

            MoveTo(LongText);
            Wait(Delay);

            await Assert.That(before).IsEqualTo("Field");
            await Assert.That(opened).IsEqualTo("None");
            await Assert.That(Ui!.Layers.Menu).IsNotNull();
            await Assert.That(Shown).IsEqualTo("None");
        }

        [Test]
        public async Task FieldBesideItsVisibleNameHasNone()
        {
            var text = "";

            Show(ui =>
            {
                using (ui.Row("Volume:"))
                {
                    ui.TextField("", ref text);
                }
            });

            RestOn("Volume");

            await Assert.That(Shown).IsEqualTo("None");
        }

        /// <summary>Shows the page of the app at a size where nothing is cut.</summary>
        private void ShowMainPage(int width = 900)
        {
            TestApp.Window.RequestFrame(new Size(width, 600), 1);
            TestApp.ShowMainPage();

            var build = TestApp.App.Windows[0].BuildContent!;
            Show(build);
        }

        [Test]
        public async Task TitleBarNamesOnlyTheControlsOfTheApp()
        {
            ShowMainPage();
            RestOn("System menu");
            var logo = Shown;
            MoveTo("File");
            var file = Shown;
            MoveTo("Discord");
            var discord = Shown;

            var systemButtons = string.Empty;

            foreach (var name in new[] { "Minimize", "Maximize", "Close" })
            {
                MoveToSystemButton(name);
                Wait(Delay);
                systemButtons += Shown;
            }

            await Assert.That(logo).IsEqualTo("System menu");
            await Assert.That(file).IsEqualTo("None");
            await Assert.That(discord).IsEqualTo("Discord");
            await Assert.That(systemButtons).IsEqualTo("NoneNoneNone");
        }

        [Test]
        [Arguments("Minimize")]
        [Arguments("Maximize")]
        [Arguments("Close")]
        public async Task FocusedControlShowsNoneWhileThePointerIsOnAWindowButton(string name)
        {
            ShowMainPage();

            while (!Find("Discord").IsFocused)
            {
                Input.Type(SDL_Keycode.SDLK_TAB);
                RunFrame();
            }

            Wait(Delay);
            var focused = Shown;
            MoveToSystemButton(name);
            var reached = Shown;
            Wait(Delay);
            var rested = Shown;

            // The other order
            Input.Type(SDL_Keycode.SDLK_TAB, SDL_Keymod.SDL_KMOD_LSHIFT);
            Input.Type(SDL_Keycode.SDLK_TAB);
            RunFrame();
            Wait(Delay);

            await Assert.That(focused).IsEqualTo("Discord");
            await Assert.That(reached).IsEqualTo("None");
            await Assert.That(rested).IsEqualTo("None");
            await Assert.That(Find("Discord").IsFocused).IsTrue();
            await Assert.That(Shown).IsEqualTo("None");
        }

        [Test]
        public async Task ItemsOfANarrowMenuBarShowTheirNames()
        {
            ShowMainPage(width: 390);
            RestOn("Settings");
            var pointed = Shown;

            Input.Type(SDL_Keycode.SDLK_F10);
            RunFrame();
            var before = Shown;
            Wait(Delay);
            var first = Shown;
            Input.Type(SDL_Keycode.SDLK_RIGHT);
            RunFrame();
            Wait(Delay);
            var second = Shown;
            Input.Type(SDL_Keycode.SDLK_ESCAPE);
            RunFrame();
            Wait(Delay);

            await Assert.That(pointed).IsEqualTo("Settings");
            await Assert.That(before).IsEqualTo("None");
            await Assert.That(first).IsEqualTo("File");
            await Assert.That(second).IsEqualTo("Explorer");
            await Assert.That(Shown).IsEqualTo("None");
        }

        [Test]
        public async Task ArrowKeysShowThePathOfTheNextTab()
        {
            ShowMainPage();

            foreach (var name in new[] { "a.txt", "b.txt" })
            {
                var file = new Tab(TestApp.App, name, $"D:/folder/{name}", AppIcons.ForExtension("txt"), static (tab, _) => Task.FromResult<View>(new TestView(tab)));
                TestApp.App.ActiveTabs.Add(file);
                TestApp.Load(file);
            }

            RunFrame();
            Content.Act(Content.Describe().Single(static entry => entry.Role == Role.TabList), ControlAction.Focus);
            RunFrame();

            Input.Type(SDL_Keycode.SDLK_LEFT);
            RunFrame();
            var before = Shown;
            Wait(Delay);
            var left = Shown;
            Input.Type(SDL_Keycode.SDLK_RIGHT);
            RunFrame();
            Wait(Delay);

            await Assert.That(before).IsEqualTo("None");
            await Assert.That(left).IsEqualTo("D:/folder/a.txt");
            await Assert.That(Shown).IsEqualTo("D:/folder/b.txt");
        }

        [Test]
        public async Task TabShowsItsPathUnlessTheTitleIsTheSame()
        {
            ShowMainPage();
            var file = new Tab(TestApp.App, "a.txt", "D:/folder/a.txt", AppIcons.ForExtension("txt"), static (tab, _) => Task.FromResult<View>(new TestView(tab)));
            TestApp.OpenTab("Settings");
            TestApp.App.ActiveTabs.Add(file);
            TestApp.Load(file);
            RunFrame();

            RestOn("a.txt");
            var path = Shown;
            MoveTo("a.txt Close");
            var close = Shown;
            MoveTo("Settings");
            var settings = Shown;
            var description = Content.Describe().Single(static entry => entry is { Name: "a.txt", Role: Role.Tab }).Description;

            // The bar is one stop, so the tooltip is that of the selected tab
            Content.Act(Content.Describe().Single(static entry => entry.Role == Role.TabList), ControlAction.Focus);
            RunFrame();
            Input.Type(SDL_Keycode.SDLK_TAB);
            Input.Type(SDL_Keycode.SDLK_TAB, SDL_Keymod.SDL_KMOD_LSHIFT);
            RunFrame();
            Wait(Delay);

            await Assert.That(path).IsEqualTo("D:/folder/a.txt");
            await Assert.That(close).IsEqualTo("Close");
            await Assert.That(settings).IsEqualTo("None");
            await Assert.That(description).IsEqualTo("D:/folder/a.txt");
            await Assert.That(Shown).IsEqualTo("D:/folder/a.txt");
        }

        [Test]
        public void ShownTooltipAllocatesNothing()
        {
            ShowButtons();
            RestOn("First");

            RepeatedFrame.AllocatesNothing(() => Content.Build(WindowSize, 1, Time));
        }
    }
}
