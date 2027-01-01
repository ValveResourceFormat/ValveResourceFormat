using System.Drawing;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using SDL;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace Tests.Viewer
{
    /// <summary>Tests from the event of SDL to the result of a control.</summary>
    public sealed class InputTest : IDisposable
    {
        private readonly TestPlatform Platform = new();
        private readonly TestApp TestApp;

        /// <summary>Buttons of the last build, by their text.</summary>
        private readonly Dictionary<string, Control> Buttons = [];

        /// <summary>Texts of the clicked buttons, in the order of the clicks.</summary>
        private readonly List<string> Clicks = [];

        private TestInput Input => TestApp.Input;

        public InputTest()
        {
            TestApp = new TestApp(Platform, new Size(400, 600));
        }

        public void Dispose() => TestApp.Dispose();

        private void RunFrame() => TestApp.RunFrame();

        /// <summary>Shows a page in a first frame.</summary>
        private void Show(Action<Ui> build)
        {
            TestApp.App.Windows[0].BuildContent = ui =>
            {
                Buttons.Clear();

                using (ui.Column())
                {
                    build(ui);
                }
            };

            RunFrame();
        }

        private bool AddButton(Ui ui, string text, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
        {
            var isClicked = ui.Button(text, file: file, line: line);
            Buttons.Add(text, (Control)ui.Nodes[^1]);

            if (isClicked)
            {
                Clicks.Add(text);
            }

            return isClicked;
        }

        private void AddThreeButtons(Ui ui)
        {
            AddButton(ui, "First");
            AddButton(ui, "Second");
            AddButton(ui, "Third");
        }

        private string GetFocused() => Buttons.SingleOrDefault(button => button.Value.Look.HasFocusRing).Key ?? "None";

        private async Task AssertClicks(string expected) => await Assert.That(string.Join(' ', Clicks)).IsEqualTo(expected);

        [Test]
        public async Task KeyBehindAClickReachesTheControlThatTheClickOpened()
        {
            var page = new Page();
            var isOpen = false;

            Show(ui =>
            {
                if (AddButton(ui, "Open"))
                {
                    isOpen = true;
                    page.FocusMain();
                }

                if (isOpen)
                {
                    using (ui.Page(page))
                    {
                        AddButton(ui, "Cancel");
                        ui.NextIsMain();
                        AddButton(ui, "OK");
                    }
                }
            });

            Input.Click(Buttons["Open"]);
            TestApp.Type(SDL_Keycode.SDLK_RETURN);

            await AssertClicks("Open OK");
        }

        [Test]
        public async Task PageKeepsTheRequestForTheFocusUntilTheUserGoesElsewhere()
        {
            var page = new Page();
            var isLoaded = false;

            Show(ui =>
            {
                AddButton(ui, "Beside");

                using (ui.Page(page))
                {
                    if (isLoaded)
                    {
                        ui.NextIsMain();
                        AddButton(ui, "Main");
                    }
                }
            });

            TestApp.Run(page.FocusMain);
            TestApp.Run(() => isLoaded = true);
            TestApp.Type(SDL_Keycode.SDLK_RETURN);
            await AssertClicks("Main");

            TestApp.Run(() => isLoaded = false);
            TestApp.Run(page.FocusMain);
            TestApp.Click("Beside");
            TestApp.Run(() => isLoaded = true);
            TestApp.Type(SDL_Keycode.SDLK_RETURN);
            await AssertClicks("Main Beside Beside");
        }

        [Test]
        [Arguments(false, "New")]
        [Arguments(true, "Beside Beside")]
        public async Task ReplacedPagePassesOnTheRequestForTheFocus(bool goesElsewhere, string clicks)
        {
            var page = new Page();

            Show(ui =>
            {
                AddButton(ui, "Beside");
                ui.BuildPage(page);
            });

            TestApp.Run(page.FocusLast);

            if (goesElsewhere)
            {
                TestApp.Click("Beside");
            }

            TestApp.Run(() => page = page.Replace(ui => AddButton(ui, "New")));
            TestApp.Type(SDL_Keycode.SDLK_RETURN);
            await AssertClicks(clicks);
        }

        [Test]
        public async Task WorkPostedByAClickRunsBeforeTheNextInput()
        {
            Show(ui =>
            {
                if (AddButton(ui, "Post"))
                {
                    TestApp.Post(() => Clicks.Add("Work"));
                }
            });

            Input.Click(Buttons["Post"]);
            TestApp.Type(SDL_Keycode.SDLK_RETURN);

            await AssertClicks("Post Work Post Work");
        }

        [Test]
        public async Task ClicksGoByTheShownFrame()
        {
            var isMoved = false;

            Show(ui =>
            {
                if (isMoved)
                {
                    ui.Label("New\nlines");
                }

                isMoved |= AddButton(ui, "First");
                AddButton(ui, "Second");
            });

            Input.Click(Buttons["First"]);
            Input.Click(Buttons["Second"]);
            RunFrame();

            await AssertClicks("First Second");
        }

        [Test]
        public async Task EnterActsOncePerPress()
        {
            Show(AddThreeButtons);

            Input.Type(SDL_Keycode.SDLK_TAB);
            Input.PressKey(SDL_Keycode.SDLK_RETURN);
            RunFrame();
            await AssertClicks("First");

            Input.PressKey(SDL_Keycode.SDLK_RETURN, isRepeat: true);
            Input.PressKey(SDL_Keycode.SDLK_RETURN, isRepeat: true);
            Input.ReleaseKey(SDL_Keycode.SDLK_RETURN);
            Input.Type(SDL_Keycode.SDLK_RETURN, SDL_Keymod.SDL_KMOD_LCTRL);
            TestApp.Type(SDL_Keycode.SDLK_RETURN, SDL_Keymod.SDL_KMOD_LALT);
            await AssertClicks("First");

            TestApp.Type(SDL_Keycode.SDLK_RETURN, SDL_Keymod.SDL_KMOD_RSHIFT);
            await AssertClicks("First First");
        }

        [Test]
        public async Task SpaceActsOnRelease()
        {
            Show(AddThreeButtons);
            var button = Buttons["First"];

            Input.Type(SDL_Keycode.SDLK_TAB);
            Input.PressKey(SDL_Keycode.SDLK_SPACE);
            Input.PressKey(SDL_Keycode.SDLK_SPACE, isRepeat: true);
            RunFrame();
            await Assert.That(button.Look.State).IsEqualTo(ControlState.Pressed);
            await AssertClicks("");

            Input.ReleaseKey(SDL_Keycode.SDLK_SPACE);
            RunFrame();
            await Assert.That(button.Look.State).IsEqualTo(ControlState.Normal);
            await AssertClicks("First");

            // Alt+Space opens the system menu
            Input.Type(SDL_Keycode.SDLK_SPACE, SDL_Keymod.SDL_KMOD_LALT);

            // Moving the focus takes the press back
            Input.PressKey(SDL_Keycode.SDLK_SPACE);
            Input.PressKey(SDL_Keycode.SDLK_TAB);
            Input.ReleaseKey(SDL_Keycode.SDLK_SPACE);
            TestApp.Type(SDL_Keycode.SDLK_TAB, SDL_Keymod.SDL_KMOD_LSHIFT);
            await Assert.That(GetFocused()).IsEqualTo("First");
            await AssertClicks("First");
        }

        [Test]
        public async Task LosingTheWindowTakesThePressBack()
        {
            Show(AddThreeButtons);
            var button = Buttons["First"];

            Input.Type(SDL_Keycode.SDLK_TAB);
            Input.PressKey(SDL_Keycode.SDLK_SPACE);
            RunFrame();
            Input.DeactivateWindow(SDL_Keycode.SDLK_SPACE);
            RunFrame();
            await Assert.That(button.Look).IsEqualTo(new ControlLook(ControlState.Normal));

            // The button has the focus again when the window comes back
            Input.Send(SDL_EventType.SDL_EVENT_WINDOW_FOCUS_GAINED);
            RunFrame();
            await Assert.That(button.Look).IsEqualTo(new ControlLook(ControlState.Normal, HasFocusRing: true));

            Input.MoveTo(button);
            Input.Press();
            Input.Send(SDL_EventType.SDL_EVENT_WINDOW_FOCUS_LOST);
            RunFrame();
            await Assert.That(button.Look.State).IsEqualTo(ControlState.Hovered);

            Input.Release();
            RunFrame();
            await AssertClicks("");
        }

        [Test]
        public async Task DisabledButtonLosesPressAndFocus()
        {
            var isDisabled = false;

            Show(ui =>
            {
                AddButton(ui, "First");

                using (ui.Disable(isDisabled))
                {
                    AddButton(ui, "Second");
                }

                AddButton(ui, "Third");
            });

            var button = Buttons["Second"];

            Input.MoveTo(button);
            Input.Press();
            RunFrame();
            await Assert.That(Platform.PointerShape).IsEqualTo(PointerShape.Hand);

            TestApp.Run(() => isDisabled = true);
            await Assert.That(button.Look.State).IsEqualTo(ControlState.Disabled);
            await Assert.That(Platform.PointerShape).IsEqualTo(PointerShape.Arrow);

            TestApp.Run(() => isDisabled = false);
            Input.Release();
            RunFrame();
            await Assert.That(button.Look.State).IsEqualTo(ControlState.Hovered);

            // The focus does not come back, but Tab continues from there
            Input.Type(SDL_Keycode.SDLK_RETURN);
            TestApp.Type(SDL_Keycode.SDLK_TAB);
            await Assert.That(GetFocused()).IsEqualTo("Third");

            TestApp.Run(() => isDisabled = true);
            TestApp.Click("Second");
            await AssertClicks("");
        }

        [Test]
        [Arguments(true)]
        [Arguments(false)]
        public async Task ButtonThatPostedWorkDisablesOrRemovesTakesNoInputInTheSameFrame(bool isRemoved)
        {
            var isAvailable = true;

            Show(ui =>
            {
                AddButton(ui, "Other");

                using (ui.Disable(!isAvailable))
                {
                    if (isAvailable || !isRemoved)
                    {
                        AddButton(ui, "Fire");
                    }
                }
            });

            var button = Buttons["Fire"];

            // The release of the mouse
            Input.MoveTo(button);
            Input.Press();
            RunFrame();
            TestApp.Post(() => isAvailable = false);
            Input.Release();
            RunFrame();
            await AssertClicks("");

            // The release of Space
            TestApp.Run(() => isAvailable = true);
            FocusFire();
            Input.PressKey(SDL_Keycode.SDLK_SPACE);
            RunFrame();
            await Assert.That(button.Look.State).IsEqualTo(ControlState.Pressed);
            TestApp.Post(() => isAvailable = false);
            Input.ReleaseKey(SDL_Keycode.SDLK_SPACE);
            RunFrame();
            await AssertClicks("");

            // A press leaves the focus where it was
            TestApp.Run(() => isAvailable = true);
            TestApp.Click("Other");
            TestApp.Post(() => isAvailable = false);
            Input.Click(button);
            TestApp.Type(SDL_Keycode.SDLK_RETURN);
            await AssertClicks("Other Other");

            // Presses the button without a release on it
            void FocusFire()
            {
                Input.MoveTo(button);
                Input.Press();
                Input.MoveTo(new Point(390, 590));
                Input.Release();
                RunFrame();
            }
        }

        [Test]
        public async Task TabContinuesBesideARemovedPage()
        {
            var tab = new object();
            var preview = new Page();
            var showsPreview = true;

            Show(ui =>
            {
                AddButton(ui, "Before");

                using (ui.Item(tab))
                {
                    if (showsPreview)
                    {
                        using (ui.Page(preview))
                        {
                            AddButton(ui, "Inside");
                        }
                    }

                    AddButton(ui, "Beside");
                }
            });

            TestApp.Click("Inside");
            TestApp.Run(() => showsPreview = false);
            TestApp.Type(SDL_Keycode.SDLK_TAB);

            await Assert.That(GetFocused()).IsEqualTo("Beside");
        }

        [Test]
        public async Task ViewMayReturnEarlyAfterAnInput()
        {
            var entry = new object();

            Show(ui =>
            {
                if (AddButton(ui, "Return"))
                {
                    return;
                }

                using (ui.Item(entry))
                {
                    AddButton(ui, "Entry");
                }
            });

            var before = Buttons["Entry"];
            Input.Click(Buttons["Return"]);
            Input.Click(before);
            RunFrame();

            await Assert.That(Buttons["Entry"]).IsSameReferenceAs(before);
            await AssertClicks("Return Entry");
        }

        [Test]
        public async Task FoldedGroupKeepsATypedNumberAndTheShortcutsOfTheControlsInside()
        {
            var number = 0;
            var saves = 0;

            Show(ui =>
            {
                using (ui.Group("Group"))
                {
                    ui.NumberField("Number", ref number, 0, 100);

                    if (ui.Shortcut(new(Key.S, Ctrl: true)))
                    {
                        saves++;
                    }
                }

                AddButton(ui, "Below");
            });

            var content = TestApp.Content;
            ControlEntry Find(string name) => content.Describe().Single(entry => entry.Name == name);

            Input.Click(Find("Number").Control);
            Input.TypeText("7");
            RunFrame();
            content.Act(Find("Group"), ControlAction.Collapse);
            RunFrame();
            RunFrame();
            await Assert.That(number).IsEqualTo(7);
            await Assert.That(Find("Number").IsHidden && !Find("Number").IsFocused).IsTrue();

            Input.Type(SDL_Keycode.SDLK_S, SDL_Keymod.SDL_KMOD_LCTRL);
            await Assert.That(Find("Group").IsExpanded).IsFalse();
            Input.Click(Find("Group").Control);
            RunFrame();
            await Assert.That(saves).IsEqualTo(1);
            await Assert.That(Find("Number").IsHidden).IsFalse();

            // The field that folds in the same frame is no stop on the way to the button
            Input.Type(SDL_Keycode.SDLK_LEFT);
            TestApp.Type(SDL_Keycode.SDLK_TAB);
            await Assert.That(GetFocused()).IsEqualTo("Below");
        }

        [Test]
        public async Task OnlyConsecutiveMovesAreJoined()
        {
            var inputs = new List<InputEvent>();
            RunFrame();

            Input.MoveTo(new Point(1, 1));
            Input.MoveTo(new Point(2, 2));
            Input.Press();
            Input.MoveTo(new Point(3, 3));
            Input.MoveTo(new Point(4, 4));
            Input.Release();
            TestApp.Window.TakeInputs(inputs);

            await Assert.That(string.Join(' ', inputs.Select(input => input.Position.X))).IsEqualTo("2 2 4 4");
            await Assert.That(string.Join(' ', inputs.Select(input => input.Distance.X))).IsEqualTo("2 0 2 0");

            TestApp.Window.TakeInputs(inputs);
            await Assert.That(inputs.Count).IsEqualTo(0);
        }
    }
}
