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
    /// <summary>Tests of the keys in a menu bar with two menus and two buttons.</summary>
    public sealed class MenuKeysTest : IDisposable
    {
        private static readonly Icon Icon = AppIcons.Icons["Open"];

        private readonly TestPlatform Platform = new();
        private readonly TestApp TestApp;
        private readonly List<string> Results = [];
        private string Text = "text";

        /// <summary>Builder of the window, set in each build.</summary>
        private Ui? Ui;

        private TestInput Input => TestApp.Input;

        private UiWindow Content => TestApp.App.Windows[0].Content;

        /// <summary>Open menu, chosen item and focused control, such as "File: Open, File".</summary>
        private string State
        {
            get
            {
                var layers = Ui!.Layers;
                return $"{layers.Opener?.Name ?? "-"}: {layers.Chosen?.Name ?? "-"}, {Ui.Focus.Control?.Name ?? "-"}";
            }
        }

        public MenuKeysTest()
        {
            TestApp = new TestApp(Platform, new Size(800, 600));
            TestApp.App.Windows[0].BuildContent = Build;
            TestApp.RunFrame();
            TestApp.RunUntilIconsShow();
            Click("Field");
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
        }

        /// <summary>Notes a chosen item, and the control with the focus at that time.</summary>
        private void AddResult(bool isChosen, string name)
        {
            if (isChosen)
            {
                Results.Add($"{name} {Ui!.Focus.Control?.Name}");
            }
        }

        private Control Find(string name) => Content.Describe().Single(entry => entry.Name == name && entry.Role != Role.Menu).Control;

        private void Click(string name)
        {
            Input.Click(Find(name));
            TestApp.RunFrame();
        }

        private void MoveTo(string name)
        {
            Input.MoveTo(Find(name));
            TestApp.RunFrame();
        }

        /// <summary>Presses and releases keys, with a frame and the state after each one.</summary>
        private string Play(params ReadOnlySpan<SDL_Keycode> keys)
        {
            var states = new List<string>();

            foreach (var key in keys)
            {
                Input.Type(key);
                TestApp.RunFrame();
                states.Add(State);
            }

            return string.Join(" | ", states);
        }

        private void PressAlt()
        {
            Input.PressKey(SDLK_LALT, SDL_KMOD_LALT);
            Input.PressKey(SDLK_LALT, SDL_KMOD_LALT, isRepeat: true);
            Input.ReleaseKey(SDLK_LALT);
            TestApp.RunFrame();
        }

        /// <summary>Holds Alt while pressing and releasing a key.</summary>
        private void TypeWithAlt(SDL_Keycode key)
        {
            Input.PressKey(SDLK_LALT, SDL_KMOD_LALT);
            Input.PressKey(key, SDL_KMOD_LALT);
            Input.PressKey(key, SDL_KMOD_LALT, isRepeat: true);
            Input.ReleaseKey(key);
            Input.ReleaseKey(SDLK_LALT);
            TestApp.RunFrame();
        }

        [Test]
        [Arguments(false)]
        [Arguments(true)]
        public async Task AltAndF10GoToTheBarAndBack(bool isF10)
        {
            void PressBarKey()
            {
                if (isF10)
                {
                    Input.PressKey(SDLK_F10);
                    Input.PressKey(SDLK_F10, isRepeat: true);
                    Input.ReleaseKey(SDLK_F10);
                    TestApp.RunFrame();
                }
                else
                {
                    PressAlt();
                }
            }

            var states = new List<string>();

            // The third one closes an open menu too
            foreach (var before in new SDL_Keycode?[] { null, null, null, SDLK_DOWN })
            {
                if (before is { } key)
                {
                    Play(key);
                }

                PressBarKey();
                states.Add(State);
            }

            await Assert.That(string.Join(" | ", states)).IsEqualTo("-: File, Menu bar | -: -, Field | -: File, Menu bar | -: -, Field");
            await Assert.That(Platform.CaretPlace).IsNotNull();
        }

        [Test]
        [Arguments("key")]
        [Arguments("unknown key")]
        [Arguments("mouse")]
        [Arguments("Shift")]
        [Arguments("window")]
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
        public async Task ArrowsMoveAlongTheBarAndWrap()
        {
            var states = Play(SDLK_F10, SDLK_RIGHT, SDLK_UP, SDLK_DOWN, SDLK_HOME, SDLK_LEFT, SDLK_RIGHT, SDLK_END);

            await Assert.That(states).IsEqualTo(
                "-: File, Menu bar | -: Explorer, Menu bar | -: Explorer, Menu bar | -: Explorer, Menu bar | "
                + "-: File, Menu bar | -: Edit, Menu bar | -: File, Menu bar | -: Edit, Menu bar");
            await Assert.That(Results).IsEmpty();
        }

        [Test]
        public async Task ArrowsMoveInTheMenuAndWrap()
        {
            var states = Play(SDLK_F10, SDLK_DOWN, SDLK_UP, SDLK_DOWN, SDLK_DOWN, SDLK_DOWN, SDLK_END, SDLK_HOME);

            // A disabled item can be chosen too
            await Assert.That(states).IsEqualTo(
                "-: File, Menu bar | File: Open, File | File: Install, File | File: Open, File | "
                + "File: Add folder, File | File: Print, File | File: Install, File | File: Open, File");
        }

        [Test]
        public async Task ArrowsGoFromOneMenuToTheNext()
        {
            var states = Play(SDLK_F10, SDLK_DOWN, SDLK_LEFT, SDLK_RIGHT, SDLK_RIGHT, SDLK_LEFT);

            // Explorer has no menu, and none opens on the way back
            await Assert.That(states).IsEqualTo(
                "-: File, Menu bar | File: Open, File | Edit: Copy, Edit | File: Open, File | -: Explorer, Menu bar | -: File, Menu bar");
        }

        [Test]
        public async Task HeldArrowMovesAndOpensNothingTwice()
        {
            Play(SDLK_F10);
            Input.PressKey(SDLK_DOWN);
            Input.PressKey(SDLK_DOWN, isRepeat: true);
            Input.PressKey(SDLK_DOWN, isRepeat: true);
            TestApp.RunFrame();

            await Assert.That(State).IsEqualTo("File: Print, File");
        }

        [Test]
        public async Task EscapeClosesTheMenuAndThenLeavesTheBar()
        {
            var states = Play(SDLK_F10, SDLK_RETURN, SDLK_ESCAPE, SDLK_ESCAPE);

            // A held Escape does one thing
            Play(SDLK_F10, SDLK_DOWN);
            Input.PressKey(SDLK_ESCAPE);
            Input.PressKey(SDLK_ESCAPE, isRepeat: true);
            TestApp.RunFrame();
            var held = State;

            await Assert.That(states).IsEqualTo("-: File, Menu bar | File: Open, File | -: File, Menu bar | -: -, Field");
            await Assert.That(held).IsEqualTo("-: File, Menu bar");
        }

        [Test]
        public async Task EscapeGoesBackToTheTitleOfAMenuOpenedWithTheMouse()
        {
            Click("File");
            var states = Play(SDLK_ESCAPE, SDLK_RIGHT, SDLK_ESCAPE);

            await Assert.That(states).IsEqualTo("-: File, Menu bar | -: Explorer, Menu bar | -: -, Field");
        }

        /// <summary>Presses and releases all keys before the next frame, as in a slow frame.</summary>
        private void PlayInOneFrame(params ReadOnlySpan<SDL_Keycode> keys)
        {
            foreach (var key in keys)
            {
                Input.Type(key);
            }

            TestApp.RunFrame();
        }

        [Test]
        [Arguments(SDLK_F10)]
        [Arguments(SDLK_LALT)]
        public async Task KeysRightAfterGoingToTheBarStartAtTheFirstItem(SDL_Keycode key)
        {
            PlayInOneFrame(key, SDLK_RIGHT);
            var right = State;
            PlayInOneFrame(SDLK_ESCAPE, key, SDLK_DOWN);
            var down = State;
            PlayInOneFrame(SDLK_ESCAPE, SDLK_ESCAPE, key, SDLK_RETURN, SDLK_RETURN);

            await Assert.That(right).IsEqualTo("-: Explorer, Menu bar");
            await Assert.That(down).IsEqualTo("File: Open, File");
            await Assert.That(State).IsEqualTo("-: -, Field");
            await Assert.That(string.Join(", ", Results)).IsEqualTo("Open Field");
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
        public async Task RightAltWithoutAltGrGoesToTheBar()
        {
            Input.PressKey(SDLK_RALT, SDL_KMOD_RALT);
            Input.ReleaseKey(SDLK_RALT);
            TestApp.RunFrame();

            await Assert.That(State).IsEqualTo("-: File, Menu bar");
        }

        [Test]
        public async Task AltCompletesTheTextOfAnInputMethod()
        {
            Input.Type(SDLK_END);
            Input.Compose("abc");
            var withF10 = Play(SDLK_F10);
            PressAlt();

            // An input method uses F10 itself
            await Assert.That(withF10).IsEqualTo("-: -, Field");
            await Assert.That(State).IsEqualTo("-: File, Menu bar");
            await Assert.That(Text).IsEqualTo("textabc");
            await Assert.That(Platform.ClearedCompositions).IsEqualTo(1);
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
            await Assert.That(string.Join(", ", Results)).IsEqualTo("Open Field");
        }

        [Test]
        public async Task EnterPressesAButtonOfTheBarAndLeaves()
        {
            Play(SDLK_F10, SDLK_RIGHT, SDLK_RETURN);

            await Assert.That(State).IsEqualTo("-: -, Field");
            await Assert.That(string.Join(", ", Results)).IsEqualTo("Explorer Field");
        }

        [Test]
        public async Task DisabledItemDoesNothing()
        {
            Play(SDLK_F10, SDLK_DOWN, SDLK_P, SDLK_RETURN);
            Click("Print");

            await Assert.That(State).IsEqualTo("File: Print, File");
            await Assert.That(Results).IsEmpty();
        }

        [Test]
        public async Task TabClosesTheMenuAndLeavesTheBarToTheNextControl()
        {
            var closed = Play(SDLK_F10, SDLK_DOWN, SDLK_TAB);
            var next = Play(SDLK_F10, SDLK_TAB);

            Input.Type(SDLK_TAB, SDL_KMOD_LSHIFT);
            TestApp.RunFrame();
            var back = State;

            // Escape goes back to the control before the bar
            var left = Play(SDLK_ESCAPE);

            await Assert.That(closed).EndsWith("| -: -, Field");
            await Assert.That(next).IsEqualTo("-: File, Menu bar | -: -, Field");
            await Assert.That(back).IsEqualTo("-: File, Menu bar");
            await Assert.That(left).IsEqualTo("-: -, Field");
        }

        [Test]
        public async Task AltWithALetterOpensAMenuOrPressesAButton()
        {
            TypeWithAlt(SDLK_I);
            var opened = State;
            var closed = Play(SDLK_ESCAPE, SDLK_ESCAPE);

            TypeWithAlt(SDLK_F);
            TypeWithAlt(SDLK_E);

            // The held I doesn't start "Install", and Explorer has no access key
            await Assert.That(opened).IsEqualTo("File: Open, File");
            await Assert.That(closed).IsEqualTo("-: File, Menu bar | -: -, Field");
            await Assert.That(State).IsEqualTo("-: -, Field");
            await Assert.That(string.Join(", ", Results)).IsEqualTo("Find Field");
        }

        [Test]
        public async Task LetterInTheBarChoosesTheOnlyMatchOrGoesToTheNext()
        {
            // F is the access key of Find, so File doesn't count
            Play(SDLK_F10, SDLK_F);
            var several = Play(SDLK_F10, SDLK_E, SDLK_E, SDLK_E, SDLK_X);
            var opened = Play(SDLK_I);

            await Assert.That(string.Join(", ", Results)).IsEqualTo("Find Field");
            await Assert.That(several).IsEqualTo("-: File, Menu bar | -: Explorer, Menu bar | -: Edit, Menu bar | -: Explorer, Menu bar | -: Explorer, Menu bar");
            await Assert.That(opened).IsEqualTo("File: Open, File");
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
            await Assert.That(string.Join(", ", Results)).IsEqualTo("Add folder Field, Install Field, Open Field");
        }

        [Test]
        public async Task LetterThatChoosesAnItemIsNotTyped()
        {
            Play(SDLK_F10, SDLK_DOWN);
            Input.TypeText("o");
            Input.ReleaseKey(SDLK_O);
            Input.TypeText("y");
            TestApp.RunFrame();

            await Assert.That(string.Join(", ", Results)).IsEqualTo("Open Field");
            await Assert.That(Text).IsEqualTo("texty");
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

            await Assert.That(string.Join(", ", Results)).IsEqualTo("Open Field");
            await Assert.That(Text).IsEqualTo("texto");
        }

        [Test]
        public async Task KeysGoOnFromTheItemUnderThePointer()
        {
            Click("File");
            var opened = State;
            MoveTo("Add folder");
            var pointed = State;
            var down = Play(SDLK_DOWN, SDLK_DOWN);
            var underPointer = Find("Add folder").Look.State;

            MoveTo("Add folder");
            var rested = State;
            Input.MoveTo(Find("Add folder").Place.Location + new Size(3, 3));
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

        [Test]
        public async Task ItemOfAKeyStaysWhenThePointerLeavesTheMenu()
        {
            Click("File");
            MoveTo("Add folder");
            Play(SDLK_UP);
            MoveTo("Field");
            var left = State;
            MoveTo("Page");

            await Assert.That(left).IsEqualTo("File: Open, File");
            await Assert.That(State).IsEqualTo("File: Open, File");
        }

        [Test]
        public async Task MoveInsideATitleChoosesItAgainInTheBar()
        {
            MoveTo("Find");
            var focused = Play(SDLK_F10, SDLK_RIGHT);
            Input.MoveTo(Find("Find").Place.Location + new Size(3, 3));
            TestApp.RunFrame();
            var moved = State;
            MoveTo("Field");

            await Assert.That(focused).IsEqualTo("-: File, Menu bar | -: Explorer, Menu bar");
            await Assert.That(moved).IsEqualTo("-: Find, Menu bar");
            await Assert.That(State).IsEqualTo("-: Find, Menu bar");
        }

        [Test]
        public async Task PressBesideTheBarLeavesIt()
        {
            Play(SDLK_F10);
            Input.MoveTo(new Point(700, 500));
            Input.Press();
            Input.Release();
            TestApp.RunFrame();
            var empty = State;

            Play(SDLK_F10);
            Click("Page");

            await Assert.That(empty).IsEqualTo("-: -, Field");
            await Assert.That(State).IsEqualTo("-: -, Page");
        }

        [Test]
        public async Task ShortcutWorksFromTheBar()
        {
            Play(SDLK_F10);
            Input.Type(SDLK_O, SDL_KMOD_LCTRL);
            TestApp.RunFrame();

            await Assert.That(State).IsEqualTo("-: -, Field");
            await Assert.That(string.Join(", ", Results)).IsEqualTo("Open Field");
        }

        /// <summary>Lists the items with an underlined letter.</summary>
        private string GetUnderlined()
        {
            var items = Content.Describe().Where(static entry => entry.Role == Role.MenuItem).Select(static entry => entry.Control);
            var lines = Content.DrawList.Rects.ToArray().Where(static rect => rect.Texture == TextureKind.None && rect.Place.W - rect.Place.Y == 1 && rect.Place.Z - rect.Place.X < 15);
            var found = items.Where(item => lines.Any(line => item.Place.Contains((int)line.Place.X, (int)line.Place.Y)));

            return string.Join(' ', found.Select(static item => item.Name));
        }

        [Test]
        public async Task AccessKeysAreUnderlinedAfterKeyboardUse()
        {
            var atRest = GetUnderlined();
            PressAlt();
            var bar = GetUnderlined();
            Play(SDLK_DOWN);
            var byKey = GetUnderlined();

            Play(SDLK_F10);
            Click("File");
            var byMouse = GetUnderlined();
            Play(SDLK_X);
            var afterKey = GetUnderlined();

            await Assert.That(atRest).IsEmpty();
            await Assert.That(bar).IsEqualTo("File Find");
            await Assert.That(byKey).IsEqualTo("File Open Add folder Save as Find");
            await Assert.That(byMouse).IsEmpty();
            await Assert.That(afterKey).IsEqualTo(byKey);
        }

        [Test]
        public async Task DisabledItemIsGrayWithOnlyALineWhenChosen()
        {
            Play(SDLK_F10, SDLK_DOWN);
            var atRest = GetFills("Print");
            var place = Find("Print").Place;
            var color = GetTextColor(place);
            Play(SDLK_P);
            var chosen = GetFills("Print");

            await Assert.That(atRest).IsEmpty();
            await Assert.That(color).IsEqualTo(Theme.Current.ContrastSoft.ToArgb());
            await Assert.That(chosen).IsEqualTo("1");
            await Assert.That(GetFills("Open")).IsEmpty();
        }

        /// <summary>Widths of the lines of all boxes at the place of an item, with 0 for a fill.</summary>
        private string GetFills(string name)
        {
            var place = Find(name).Place;
            var edges = new Vector4(place.Left, place.Top, place.Right, place.Bottom);
            return string.Join(' ', Content.DrawList.Rects.ToArray().Where(rect => rect.Place == edges).Select(static rect => rect.LineWidth));
        }

        private int GetTextColor(Rectangle place)
        {
            var letter = Content.DrawList.Rects.ToArray().First(rect => rect.Texture == TextureKind.Glyph && place.Contains((int)rect.Place.X, (int)rect.Place.Y));
            var bytes = letter.TopLeftColor;
            return Color.FromArgb((int)(bytes & 0xFF), (int)(bytes >> 8 & 0xFF), (int)(bytes >> 16 & 0xFF)).ToArgb();
        }

        [Test]
        public void RepeatedFrameWithAChosenItemAllocatesNothing()
        {
            Play(SDLK_F10, SDLK_DOWN);

            RepeatedFrame.AllocatesNothing(() =>
            {
                Content.Build(new Size(800, 600), 1, TimeSpan.Zero);
                Content.Build(new Size(400, 600), 1, TimeSpan.Zero);
            });
        }
    }
}
