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

        /// <summary>Posts a change of the content like a finished job, which runs before the inputs of the next frame.</summary>
        private void Post(Action change) => TestApp.App.UiQueue.Post(_ => change(), null);

        /// <summary>Changes the content in a frame of its own.</summary>
        private void Change(Action change)
        {
            Post(change);
            RunFrame();
        }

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
        public async Task PressAndReleaseInOneFrameAreOneClick()
        {
            Show(AddThreeButtons);

            Input.Click(Buttons["Second"]);
            RunFrame();
            RunFrame();

            await AssertClicks("Second");
        }

        [Test]
        public async Task SeveralInputsInOneFrameAllCount()
        {
            Show(AddThreeButtons);

            Input.Click(Buttons["First"]);
            Input.Click(Buttons["First"]);
            Input.Type(SDL_Keycode.SDLK_RETURN);
            Input.Type(SDL_Keycode.SDLK_TAB);
            Input.Type(SDL_Keycode.SDLK_SPACE);
            Input.Type(SDL_Keycode.SDLK_RETURN);
            RunFrame();

            await AssertClicks("First First First Second Second");
        }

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
            Input.Type(SDL_Keycode.SDLK_RETURN);
            RunFrame();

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

            Change(page.FocusMain);
            Change(() => isLoaded = true);
            Input.Type(SDL_Keycode.SDLK_RETURN);
            RunFrame();
            await AssertClicks("Main");

            Change(() => isLoaded = false);
            Change(page.FocusMain);
            Input.Click(Buttons["Beside"]);
            RunFrame();
            Change(() => isLoaded = true);
            Input.Type(SDL_Keycode.SDLK_RETURN);
            RunFrame();
            await AssertClicks("Main Beside Beside");
        }

        [Test]
        public async Task HiddenPageLosesTheRequestForTheFocusWhenTheUserGoesElsewhere()
        {
            var page = new Page();
            var isShown = false;

            Show(ui =>
            {
                AddButton(ui, "Beside");

                if (isShown)
                {
                    using (ui.Page(page))
                    {
                        ui.NextIsMain();
                        AddButton(ui, "Main");
                    }
                }
            });

            Change(page.FocusMain);
            Input.Click(Buttons["Beside"]);
            RunFrame();
            Change(() => isShown = true);
            Input.Type(SDL_Keycode.SDLK_RETURN);
            RunFrame();
            await AssertClicks("Beside Beside");

            // Without a move of the focus, the request waits for the page
            Change(() => isShown = false);
            Change(page.FocusMain);
            Change(() => isShown = true);
            Input.Type(SDL_Keycode.SDLK_RETURN);
            RunFrame();
            await AssertClicks("Beside Beside Main");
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

            Change(page.FocusLast);

            if (goesElsewhere)
            {
                Input.Click(Buttons["Beside"]);
                RunFrame();
            }

            Change(() => page = page.Replace(ui => AddButton(ui, "New")));
            Input.Type(SDL_Keycode.SDLK_RETURN);
            RunFrame();
            await AssertClicks(clicks);
        }

        [Test]
        public async Task NewestRequestForTheFocusWins()
        {
            var first = new Page();
            var second = new Page();

            Show(ui =>
            {
                using (ui.Page(first))
                {
                    ui.NextIsMain();
                    AddButton(ui, "First");
                }

                using (ui.Page(second))
                {
                    ui.NextIsMain();
                    AddButton(ui, "Second");
                }
            });

            Post(first.FocusMain);
            Post(second.FocusMain);
            Input.Type(SDL_Keycode.SDLK_RETURN);
            RunFrame();
            await AssertClicks("Second");

            Post(second.FocusMain);
            Post(first.FocusMain);
            Input.Type(SDL_Keycode.SDLK_RETURN);
            RunFrame();
            await AssertClicks("Second First");
        }

        [Test]
        public async Task KeyReachesThePageThatPostedWorkOpenedInTheSameFrame()
        {
            var page = new Page();
            var isOpen = false;

            Show(ui =>
            {
                AddButton(ui, "Behind");

                if (isOpen)
                {
                    using (ui.Page(page))
                    {
                        ui.NextIsMain();
                        AddButton(ui, "OK");
                    }
                }
            });

            Input.Click(Buttons["Behind"]);
            RunFrame();

            Post(() =>
            {
                isOpen = true;
                page.FocusMain();
            });
            Input.Type(SDL_Keycode.SDLK_RETURN);
            RunFrame();

            await AssertClicks("Behind OK");
        }

        [Test]
        public async Task WorkPostedByAClickRunsBeforeTheNextInput()
        {
            Show(ui =>
            {
                if (AddButton(ui, "Post"))
                {
                    Post(() => Clicks.Add("Work"));
                }
            });

            Input.Click(Buttons["Post"]);
            Input.Type(SDL_Keycode.SDLK_RETURN);
            RunFrame();

            await AssertClicks("Post Work Post Work");
        }

        [Test]
        public async Task ClickThatClosesTheAppIsTheLastInput()
        {
            Show(ui =>
            {
                if (AddButton(ui, "Quit"))
                {
                    Post(TestApp.App.Close);
                }
            });

            using var renderer = TestApp.CreateRenderer();
            Input.Click(Buttons["Quit"]);
            Input.Click(Buttons["Quit"]);
            RunFrame();

            await AssertClicks("Quit");
            await Assert.That(Platform.PresentedSize).IsEqualTo(Size.Empty);
        }

        [Test]
        public async Task ClickNeedsTheReleaseOnTheSameButton()
        {
            Show(AddThreeButtons);

            Input.MoveTo(Buttons["First"]);
            Input.Press();
            Input.MoveTo(Buttons["Second"]);
            Input.Release();
            RunFrame();
            await AssertClicks("");

            // A release without a press is no click
            Input.Release();
            RunFrame();
            await AssertClicks("");

            Input.MoveTo(Buttons["First"]);
            Input.Press();
            Input.MoveTo(new Point(-50, 1000));
            RunFrame();
            Input.MoveTo(Buttons["First"]);
            Input.Release();
            RunFrame();
            await AssertClicks("First");
        }

        [Test]
        public async Task OnlyTheLeftMouseButtonPresses()
        {
            Show(AddThreeButtons);
            var button = Buttons["First"];

            foreach (var other in new[] { SDLButton.SDL_BUTTON_MIDDLE, SDLButton.SDL_BUTTON_RIGHT, SDLButton.SDL_BUTTON_X1 })
            {
                Input.MoveTo(button);
                Input.Press(other);
                RunFrame();
                await Assert.That(button.Look.State).IsEqualTo(ControlState.Hovered);

                Input.Release(other);
                RunFrame();
                await AssertClicks("");
            }

            // The release of another button does not end the press
            Input.Press();
            Input.Press(SDLButton.SDL_BUTTON_RIGHT);
            Input.Release(SDLButton.SDL_BUTTON_RIGHT);
            RunFrame();
            await Assert.That(button.Look.State).IsEqualTo(ControlState.Pressed);

            Input.Release();
            RunFrame();
            await AssertClicks("First");
        }

        [Test]
        public async Task ButtonThatChangesItsTextKeepsThePress()
        {
            var text = "Play";
            Show(ui => AddButton(ui, text));

            Input.MoveTo(Buttons["Play"]);
            Input.Press();
            RunFrame();
            Change(() => text = "Pause");
            Input.Release();
            RunFrame();

            await AssertClicks("Pause");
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
        public async Task ClippedPartOfAButtonTakesNoInput()
        {
            var style = new LayoutStyle { Height = Sizing.Fixed(40), ClipsY = true };

            Show(ui =>
            {
                using (ui.Enter(ui.Add<TestBox>(Role.Viewport, "Area", string.Empty, 0, style)))
                {
                    AddButton(ui, "Shown");
                    AddButton(ui, "Cut");
                }
            });

            var button = Buttons["Cut"];
            var firstHidden = new Point(button.Place.X + 5, button.Clip.Bottom);
            await Assert.That(button.Place.Contains(firstHidden)).IsTrue();

            Input.MoveTo(firstHidden);
            Input.Press();
            Input.Release();
            RunFrame();
            await Assert.That(button.Look.State).IsEqualTo(ControlState.Normal);
            await AssertClicks("");

            Input.MoveTo(firstHidden - new Size(0, 1));
            Input.Press();
            Input.Release();
            RunFrame();
            await Assert.That(button.Look.State).IsEqualTo(ControlState.Hovered);
            await AssertClicks("Cut");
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
            Input.Type(SDL_Keycode.SDLK_RETURN, SDL_Keymod.SDL_KMOD_LALT);
            RunFrame();
            await AssertClicks("First");

            Input.Type(SDL_Keycode.SDLK_RETURN, SDL_Keymod.SDL_KMOD_RSHIFT);
            RunFrame();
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
            Input.Type(SDL_Keycode.SDLK_TAB, SDL_Keymod.SDL_KMOD_LSHIFT);
            RunFrame();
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
        public async Task TabGoesThroughTheEnabledButtonsInOrder()
        {
            Show(ui =>
            {
                AddButton(ui, "First");

                using (ui.Disable(true))
                using (ui.Disable(false))
                {
                    AddButton(ui, "Disabled");
                }

                ui.Label("Label");
                AddButton(ui, "Second");
                AddButton(ui, "Third");
            });

            var order = new List<string>();

            for (var i = 0; i < 4; i++)
            {
                Input.Type(SDL_Keycode.SDLK_TAB);
                RunFrame();
                order.Add(GetFocused());
            }

            for (var i = 0; i < 3; i++)
            {
                Input.Type(SDL_Keycode.SDLK_TAB, SDL_Keymod.SDL_KMOD_LSHIFT);
                RunFrame();
                order.Add(GetFocused());
            }

            // Ctrl+Tab switches tabs, and Alt+Tab switches windows
            Input.Type(SDL_Keycode.SDLK_TAB, SDL_Keymod.SDL_KMOD_LCTRL);
            Input.Type(SDL_Keycode.SDLK_TAB, SDL_Keymod.SDL_KMOD_LALT);
            RunFrame();
            order.Add(GetFocused());

            await Assert.That(string.Join(' ', order)).IsEqualTo("First Second Third First Third Second First First");
        }

        [Test]
        public async Task ShiftTabStartsAtTheLastButton()
        {
            Show(AddThreeButtons);

            Input.Type(SDL_Keycode.SDLK_TAB, SDL_Keymod.SDL_KMOD_LSHIFT);
            RunFrame();

            await Assert.That(GetFocused()).IsEqualTo("Third");
        }

        [Test]
        public async Task FocusRingShowsOnlyAfterAKey()
        {
            Show(AddThreeButtons);
            var button = Buttons["Second"];

            Input.Click(button);
            RunFrame();
            await Assert.That(button.Look.HasFocusRing).IsFalse();

            Input.Type(SDL_Keycode.SDLK_RETURN);
            RunFrame();
            await Assert.That(button.Look.HasFocusRing).IsTrue();

            // A click on empty space leaves the focus where it is
            Input.MoveTo(new Point(390, 590));
            Input.Press();
            Input.Release();
            RunFrame();
            await Assert.That(button.Look.HasFocusRing).IsFalse();

            Input.Type(SDL_Keycode.SDLK_TAB);
            RunFrame();
            await Assert.That(GetFocused()).IsEqualTo("Third");
            await AssertClicks("Second Second");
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

            Change(() => isDisabled = true);
            await Assert.That(button.Look.State).IsEqualTo(ControlState.Disabled);
            await Assert.That(Platform.PointerShape).IsEqualTo(PointerShape.Arrow);

            Change(() => isDisabled = false);
            Input.Release();
            RunFrame();
            await Assert.That(button.Look.State).IsEqualTo(ControlState.Hovered);

            // The focus does not come back, but Tab continues from there
            Input.Type(SDL_Keycode.SDLK_RETURN);
            Input.Type(SDL_Keycode.SDLK_TAB);
            RunFrame();
            await Assert.That(GetFocused()).IsEqualTo("Third");

            Change(() => isDisabled = true);
            Input.Click(button);
            RunFrame();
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
            Post(() => isAvailable = false);
            Input.Release();
            RunFrame();
            await AssertClicks("");

            // Enter
            Change(() => isAvailable = true);
            FocusFire();
            Post(() => isAvailable = false);
            Input.Type(SDL_Keycode.SDLK_RETURN);
            RunFrame();
            await AssertClicks("");

            // The release of Space
            Change(() => isAvailable = true);
            FocusFire();
            Input.PressKey(SDL_Keycode.SDLK_SPACE);
            RunFrame();
            await Assert.That(button.Look.State).IsEqualTo(ControlState.Pressed);
            Post(() => isAvailable = false);
            Input.ReleaseKey(SDL_Keycode.SDLK_SPACE);
            RunFrame();
            await AssertClicks("");

            // A press leaves the focus where it was
            Change(() => isAvailable = true);
            Input.Click(Buttons["Other"]);
            RunFrame();
            Post(() => isAvailable = false);
            Input.Click(button);
            Input.Type(SDL_Keycode.SDLK_RETURN);
            RunFrame();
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

            Input.Click(Buttons["Inside"]);
            RunFrame();
            Change(() => showsPreview = false);
            Input.Type(SDL_Keycode.SDLK_TAB);
            RunFrame();

            await Assert.That(GetFocused()).IsEqualTo("Beside");
        }

        [Test]
        public async Task TabContinuesInTheContainerOfARemovedButton()
        {
            var tab = new object();
            var showsButton = true;

            Show(ui =>
            {
                AddButton(ui, "Before");

                using (ui.Item(tab))
                {
                    AddButton(ui, "Inside");

                    if (showsButton)
                    {
                        AddButton(ui, "Removed");
                    }
                }

                AddButton(ui, "After");
            });

            Input.Click(Buttons["Removed"]);
            RunFrame();
            Change(() => showsButton = false);
            Input.Type(SDL_Keycode.SDLK_TAB);
            RunFrame();

            await Assert.That(GetFocused()).IsEqualTo("Inside");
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
        public async Task HoverFollowsThePointerAndTheLayout()
        {
            var hasSpace = false;

            Show(ui =>
            {
                if (hasSpace)
                {
                    ui.Label("Pushes\nthe\nbuttons\ndown");
                }

                AddThreeButtons(ui);
            });

            var button = Buttons["First"];

            Input.MoveTo(button);
            RunFrame();
            await Assert.That(button.Look.State).IsEqualTo(ControlState.Hovered);
            await Assert.That(Platform.PointerShape).IsEqualTo(PointerShape.Hand);

            // The button moves away under the still pointer
            Change(() => hasSpace = true);
            await Assert.That(button.Look.State).IsEqualTo(ControlState.Normal);
            await Assert.That(Platform.PointerShape).IsEqualTo(PointerShape.Arrow);

            // While a button is pressed, no other one is hovered
            Input.MoveTo(button);
            Input.Press();
            Input.MoveTo(Buttons["Second"]);
            RunFrame();
            await Assert.That(button.Look.State).IsEqualTo(ControlState.Normal);
            await Assert.That(Buttons["Second"].Look.State).IsEqualTo(ControlState.Normal);

            Input.Release();
            RunFrame();
            await Assert.That(Buttons["Second"].Look.State).IsEqualTo(ControlState.Hovered);

            Input.Send(SDL_EventType.SDL_EVENT_WINDOW_MOUSE_LEAVE);
            RunFrame();
            await Assert.That(Buttons["Second"].Look.State).IsEqualTo(ControlState.Normal);
            await Assert.That(Platform.PointerShape).IsEqualTo(PointerShape.Arrow);
        }

        [Test]
        [Arguments(SDLButton.SDL_BUTTON_LEFT)]
        [Arguments(SDLButton.SDL_BUTTON_RIGHT)]
        public async Task DragFromEmptySpaceHoversNoButton(SDLButton mouseButton)
        {
            Show(AddThreeButtons);
            var button = Buttons["First"];

            Input.MoveTo(new Point(390, 590));
            Input.Press(mouseButton);
            Input.MoveTo(button);
            RunFrame();
            await Assert.That(button.Look.State).IsEqualTo(ControlState.Normal);
            await Assert.That(Platform.PointerShape).IsEqualTo(PointerShape.Arrow);

            Input.Release(mouseButton);
            RunFrame();
            await Assert.That(button.Look.State).IsEqualTo(ControlState.Hovered);
            await AssertClicks("");
        }

        [Test]
        public async Task OnlyConsecutiveMovesAreJoined()
        {
            var inputs = new List<InputEvent>();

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

        [Test]
        public async Task RepeatedInputAllocatesNothing()
        {
            var count = 0;

            Show(ui =>
            {
                if (ui.Button("Click"))
                {
                    count++;
                }

                if (ui.Button("Other"))
                {
                    count++;
                }
            });

            RepeatedFrame.AllocatesNothing(() =>
            {
                Input.MoveTo(new Point(10, 60));
                Input.Press();
                Input.Release();
                Input.Type(SDL_Keycode.SDLK_TAB);
                Input.Type(SDL_Keycode.SDLK_SPACE);
                RunFrame();
            });

            await Assert.That(count).IsGreaterThan(0);
        }
    }
}
