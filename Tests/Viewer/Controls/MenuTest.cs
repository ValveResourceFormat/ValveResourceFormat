using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using SDL;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;
using static SDL.SDL_Keycode;
using static SDL.SDL_Keymod;

namespace Tests.Viewer
{
    /// <summary>Tests of a menu bar with two menus and two buttons, above a page with a field and a button.</summary>
    public sealed class MenuTest : IDisposable
    {
        private static readonly Icon Icon = AppIcons.Icons["Open"];

        private readonly TestPlatform Platform = new();
        private readonly TestApp TestApp;
        private readonly List<string> Results = [];
        private string Text = "text";

        /// <summary>Builder of the window, set in each build.</summary>
        private Ui? Ui;

        private TestInput Input => TestApp.Input;

        /// <summary>Open menu, chosen item and focused control, such as "File: Open, File".</summary>
        private string State
        {
            get
            {
                var layers = Ui!.Layers;
                return $"{layers.Opener?.Name ?? "-"}: {layers.Chosen?.Name ?? "-"}, {Ui.Focus.Control?.Name ?? "-"}";
            }
        }

        public MenuTest()
        {
            TestApp = new TestApp(Platform, new Size(800, 600));
            TestApp.App.Windows[0].BuildContent = Build;
            TestApp.RunFrame();
            TestApp.RunUntilIconsShow();
            TestApp.Click("Field");
        }

        public void Dispose() => TestApp.Dispose();

        private void Build(Ui ui)
        {
            Ui = ui;

            using (ui.TitleBar())
            using (ui.TitleRow())
            using (ui.MenuBar("Menu bar"))
            {
                using (ui.Menu("File", Icon, accessKey: 'I'))
                {
                    AddResult(ui.MenuItem("Open", Icon, new(Key.O, Ctrl: true), accessKey: 'O'), "Open");
                    AddResult(ui.MenuItem("Add folder", Icon, accessKey: 'A'), "Add folder");

                    using (ui.Disable(true))
                    {
                        AddResult(ui.MenuItem("Print", Icon), "Print");
                    }

                    AddResult(ui.MenuItem("Save as", Icon, accessKey: 'A'), "Save as");
                    AddResult(ui.MenuItem("Install", Icon), "Install");
                }

                AddResult(ui.MenuItem("Explorer", Icon), "Explorer");
                AddResult(ui.MenuItem("Find", Icon, accessKey: 'F'), "Find");

                using (ui.Menu("Edit", Icon))
                {
                    AddResult(ui.MenuItem("Copy", Icon), "Copy");
                }
            }

            using (ui.Row())
            {
                ui.TextField("Field", ref Text);

                if (ui.Button("Page"))
                {
                    Results.Add("Page");
                }
            }

            if (ui.Shortcut(new(Key.W, Ctrl: true)))
            {
                Results.Add("Shortcut");
            }
        }

        /// <summary>Notes a chosen item, and the open menu and the control with the focus at that time.</summary>
        private void AddResult(bool isChosen, string name)
        {
            if (isChosen)
            {
                Results.Add($"{name} {State}");
            }
        }

        private void MoveTo(string name)
        {
            Input.MoveTo(TestApp.Find(name));
            TestApp.RunFrame();
        }

        /// <summary>Presses and releases keys, with a frame and the state after each one.</summary>
        private string Play(params ReadOnlySpan<SDL_Keycode> keys)
        {
            var states = new List<string>();

            foreach (var key in keys)
            {
                TestApp.Type(key);
                states.Add(State);
            }

            return string.Join(" | ", states);
        }

        [Test]
        public async Task ItemRunsAfterTheMenuClosedAndTheFocusIsBack()
        {
            TestApp.Click("File");
            var opened = State;
            var caret = Platform.CaretPlace;
            TestApp.Click("Install");

            await Assert.That(opened).IsEqualTo("File: -, File");
            await Assert.That(caret).IsNull();
            await Assert.That(string.Join(" | ", Results)).IsEqualTo("Install -: -, Field");
            await Assert.That(State).IsEqualTo("-: -, Field");
            await Assert.That(Platform.CaretPlace).IsNotNull();
        }

        [Test]
        [Arguments(SDLButton.SDL_BUTTON_LEFT)]
        [Arguments(SDLButton.SDL_BUTTON_RIGHT)]
        public async Task ClickOutsideOnlyCloses(SDLButton button)
        {
            TestApp.Click("File");
            var isCovered = TestApp.Content.Describe().Single(static entry => entry.Name == "Page").IsCovered;

            MoveTo("Page");
            var look = TestApp.Find("Page").Look.State;
            TestApp.Click("Page", button);
            var closed = State;
            var before = Results.Count;

            TestApp.Click("Page");

            await Assert.That(isCovered).IsTrue();
            await Assert.That(look).IsEqualTo(ControlState.Normal);
            await Assert.That(closed).IsEqualTo("-: -, Field");
            await Assert.That(before).IsEqualTo(0);
            await Assert.That(string.Join(" | ", Results)).IsEqualTo("Page");
        }

        [Test]
        public async Task ReleaseOutsideAfterAPressOnAnItemOnlyCloses()
        {
            TestApp.Click("File");
            MoveTo("Open");
            Input.Press();
            MoveTo("Add folder");
            Input.Release();
            TestApp.RunFrame();
            await Assert.That(State).StartsWith("File: ");

            MoveTo("Open");
            Input.Press();
            MoveTo("Page");
            Input.Release();
            TestApp.RunFrame();
            await Assert.That(State).IsEqualTo("-: -, Field");
            await Assert.That(Results).IsEmpty();
        }

        [Test]
        public async Task KeysOfAnOpenMenuDontReachTheFieldBehind()
        {
            Input.Type(SDLK_END);
            TestApp.Click("File");
            Input.TypeText("x");
            Input.Type(SDLK_BACKSPACE);
            TestApp.Type(SDLK_SPACE);
            var open = State;

            // Close the menu, and leave the bar
            Input.Type(SDLK_ESCAPE);
            Input.Type(SDLK_ESCAPE);
            Input.TypeText("y");
            TestApp.RunFrame();

            await Assert.That(open).StartsWith("File: ");
            await Assert.That(State).IsEqualTo("-: -, Field");
            await Assert.That(Text).IsEqualTo("texty");
        }

        [Test]
        public async Task ShortcutsWorkWithAndWithoutTheMenu()
        {
            Input.PressKey(SDLK_O, SDL_KMOD_LCTRL);
            Input.PressKey(SDLK_O, SDL_KMOD_LCTRL, isRepeat: true);
            TestApp.Type(SDLK_O, SDL_KMOD_LCTRL | SDL_KMOD_LSHIFT);

            TestApp.Click("File");
            TestApp.Type(SDLK_O, SDL_KMOD_LCTRL);
            var closed = State;

            TestApp.Click("File");
            TestApp.Type(SDLK_W, SDL_KMOD_LCTRL);

            await Assert.That(closed).IsEqualTo("-: -, Field");
            await Assert.That(State).IsEqualTo("-: -, Field");
            await Assert.That(string.Join(" | ", Results)).IsEqualTo("Open -: -, Field | Open -: -, Field | Shortcut");
        }

        [Test]
        [Arguments("key")]
        [Arguments("unknown key")]
        [Arguments("mouse")]
        [Arguments("Shift")]
        [Arguments("window")]
        [Arguments("Alt+F4")]
        public async Task AltWithAnythingElseDoesNotGoToTheBar(string other)
        {
            if (other == "Shift")
            {
                Input.PressKey(SDLK_LSHIFT, SDL_KMOD_LSHIFT);
            }

            var held = other == "Shift" ? SDL_KMOD_LALT | SDL_KMOD_LSHIFT : SDL_KMOD_LALT;
            Input.PressKey(SDLK_LALT, held);

            switch (other)
            {
                case "key":
                    Input.Type(SDLK_X, SDL_KMOD_LALT);
                    break;

                case "unknown key":
                    Input.Type(SDLK_COMMA, SDL_KMOD_LALT);
                    break;

                case "mouse":
                    Input.Press();
                    Input.Release();
                    break;

                case "Alt+F4":
                    // The system keeps the press of F4, and an open dialog refuses to close the app
                    TestApp.OpenDialog();
                    TestApp.RunFrames();
                    var closing = TestApp.Window.CloseRequested!();
                    TestApp.RunFrames();
                    await closing;
                    break;

                case "window":
                    Input.Send(SDL_EventType.SDL_EVENT_WINDOW_FOCUS_LOST);
                    Input.Send(SDL_EventType.SDL_EVENT_WINDOW_FOCUS_GAINED);
                    break;
            }

            Input.ReleaseKey(SDLK_LALT);
            TestApp.RunFrame();

            await Assert.That(State).IsEqualTo("-: -, Field");
        }

        [Test]
        [Arguments("nothing", "Other")]
        [Arguments("open menu", "Open")]
        [Arguments("folded group", "")]
        public async Task AccessKeyPressesAButtonThatShowsUnlessAMenuIsOpen(string state, string pressed)
        {
            TestApp.App.Windows[0].BuildContent = ui =>
            {
                Build(ui);

                using (ui.Group("Group"))
                {
                    if (ui.Button("Other", accessKey: 'O'))
                    {
                        Results.Add("Other");
                    }
                }
            };
            TestApp.Content.SetOutdated();
            TestApp.RunFrame();

            if (state == "open menu")
            {
                Input.Type(SDLK_I, SDL_KMOD_LALT);
            }
            else if (state == "folded group")
            {
                TestApp.Click("Group");
            }

            TestApp.Type(SDLK_O, SDL_KMOD_LALT);

            // Without the name of the focused control
            await Assert.That(string.Join('|', Results.Select(static result => result.Split(' ')[0]))).IsEqualTo(pressed);
        }

        [Test]
        public async Task AltGrTypesAndIsNoAlt()
        {
            TestApp.Window.HasAltGr = true;
            Input.PressKey(SDLK_RALT, SDL_KMOD_RALT);
            Input.ReleaseKey(SDLK_RALT);
            TestApp.RunFrame();
            var alone = State;

            foreach (var key in new[] { SDLK_F, SDLK_I })
            {
                Input.PressKey(SDLK_RALT, SDL_KMOD_RALT);
                Input.PressKey(key, SDL_KMOD_RALT);
                Input.SendText("[");
                Input.ReleaseKey(key);
                Input.ReleaseKey(SDLK_RALT);
            }

            TestApp.RunFrame();

            await Assert.That(alone).IsEqualTo("-: -, Field");
            await Assert.That(State).IsEqualTo("-: -, Field");
            await Assert.That(Results).IsEmpty();
            await Assert.That(Text).IsEqualTo("text[[");
        }

        [Test]
        public async Task HeldEnterOpensTheMenuAndChoosesNothing()
        {
            Play(SDLK_F10);
            Input.PressKey(SDLK_RETURN);
            Input.PressKey(SDLK_RETURN, isRepeat: true);
            Input.ReleaseKey(SDLK_RETURN);
            TestApp.RunFrame();
            var opened = State;

            Input.PressKey(SDLK_RETURN);
            Input.PressKey(SDLK_RETURN, isRepeat: true);
            TestApp.RunFrame();

            await Assert.That(opened).IsEqualTo("File: Open, File");
            await Assert.That(State).IsEqualTo("-: -, Field");
            await Assert.That(string.Join(" | ", Results)).IsEqualTo("Open -: -, Field");
        }

        [Test]
        public async Task LetterInAMenuChoosesTheOnlyMatchOrGoesToTheNext()
        {
            var states = Play(SDLK_F10, SDLK_DOWN, SDLK_A, SDLK_A, SDLK_A, SDLK_S, SDLK_X);
            var before = Results.Count;
            Play(SDLK_RETURN, SDLK_F10, SDLK_DOWN, SDLK_I, SDLK_F10, SDLK_DOWN, SDLK_O);

            // "Save as" has an access key, so its first letter doesn't count
            await Assert.That(states).EndsWith("File: Add folder, File | File: Save as, File | File: Add folder, File | File: Add folder, File | File: Add folder, File");
            await Assert.That(before).IsEqualTo(0);
            await Assert.That(string.Join(" | ", Results)).IsEqualTo("Add folder -: -, Field | Install -: -, Field | Open -: -, Field");
        }

        [Test]
        public async Task HeldLetterThatChoosesAnItemIsNotTyped()
        {
            Play(SDLK_F10);
            Input.PressKey(SDLK_DOWN);
            Input.PressKey(SDLK_O);

            for (var i = 0; i < 3; i++)
            {
                TestApp.RunFrame();
                Input.PressKey(SDLK_O, isRepeat: true);
                Input.SendText("o");

                // Another key that was still held
                Input.ReleaseKey(SDLK_DOWN);
            }

            Input.ReleaseKey(SDLK_O);
            Input.TypeText("o");
            TestApp.RunFrame();

            await Assert.That(string.Join(" | ", Results)).IsEqualTo("Open -: -, Field");
            await Assert.That(Text).IsEqualTo("texto");
        }

        [Test]
        public async Task OnlyFunctionKeysAndCommandsReachShortcutsBehindAnOpenMenu()
        {
            Shortcut[] shortcuts = [new(Key.Down), new(Key.Enter), new(Key.A), new(Key.Space), new(Key.F5)];
            TestApp.App.Windows[0].BuildContent = ui =>
            {
                Build(ui);

                foreach (var shortcut in shortcuts)
                {
                    AddResult(ui.Shortcut(shortcut), shortcut.ToString());
                }
            };

            Play(SDLK_F10, SDLK_DOWN, SDLK_DOWN, SDLK_SPACE, SDLK_A, SDLK_RETURN);
            Play(SDLK_F10, SDLK_DOWN, SDLK_F5);

            await Assert.That(string.Join(" | ", Results)).IsEqualTo("Save as -: -, Field | F5 -: -, Field");
        }

        [Test]
        public async Task SeparatorsStandOnlyBetweenItems()
        {
            TestApp.App.Windows[0].BuildContent = static ui =>
            {
                using (ui.TitleBar())
                using (ui.TitleRow())
                using (ui.MenuBar("Menu bar"))
                using (ui.Menu("File", Icon))
                {
                    ui.MenuSeparator();
                    ui.MenuItem("a", Icon);
                    ui.MenuItem("b", Icon);
                    ui.MenuSeparator();
                    ui.MenuSeparator();
                    ui.MenuItem("c", Icon);
                    ui.MenuSeparator();
                }
            };
            TestApp.Content.SetOutdated();
            TestApp.RunFrame();
            TestApp.Click("File");

            var menu = TestApp.FindEntry("File", Role.Menu).Bounds;
            var a = TestApp.Find("a").Place;
            var b = TestApp.Find("b").Place;
            var c = TestApp.Find("c").Place;

            await Assert.That(b.Top).IsEqualTo(a.Bottom);
            await Assert.That(c.Top - b.Bottom).IsEqualTo(Theme.Spacing);
            await Assert.That(menu.Bottom - c.Bottom).IsEqualTo(a.Top - menu.Top);
        }

        [Test]
        public async Task KeysGoOnFromTheItemUnderThePointer()
        {
            TestApp.Click("File");
            var opened = State;
            MoveTo("Add folder");
            var pointed = State;
            var down = Play(SDLK_DOWN, SDLK_DOWN);
            var underPointer = TestApp.Find("Add folder").Look.State;

            MoveTo("Add folder");
            var rested = State;
            Input.MoveTo(TestApp.Find("Add folder").Place.Location + new Size(3, 3));
            TestApp.RunFrame();
            var moved = State;

            MoveTo("Open");
            var other = State;
            MoveTo("Field");

            await Assert.That(opened).IsEqualTo("File: -, File");
            await Assert.That(pointed).IsEqualTo("File: Add folder, File");
            await Assert.That(down).IsEqualTo("File: Print, File | File: Save as, File");
            await Assert.That(underPointer).IsEqualTo(ControlState.Normal);
            await Assert.That(rested).IsEqualTo("File: Save as, File");
            await Assert.That(moved).IsEqualTo("File: Add folder, File");
            await Assert.That(other).IsEqualTo("File: Open, File");
            await Assert.That(State).IsEqualTo("File: -, File");
        }
    }
}
