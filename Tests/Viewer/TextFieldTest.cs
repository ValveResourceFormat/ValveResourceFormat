using System.Drawing;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using SDL;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;
using static SDL.SDL_Keycode;
using static SDL.SDL_Keymod;

namespace Tests.Viewer
{
    /// <summary>Tests from the event of SDL to the text that the view gets.</summary>
    public sealed class TextFieldTest : IDisposable
    {
        private const int FieldWidth = 200;

        private readonly TestPlatform Platform = new();
        private readonly TestApp TestApp;

        /// <summary>Controls of the last build, by their name.</summary>
        private readonly Dictionary<string, Control> Controls = [];

        /// <summary>Texts of the view, by the name of the field.</summary>
        private readonly Dictionary<string, string> Texts = [];

        /// <summary>Results of the controls, in order.</summary>
        private readonly List<string> Results = [];

        private TimeSpan Time;

        private TestInput Input => TestApp.Input;

        private Control Field => Controls["First"];

        public TextFieldTest()
        {
            TestApp = new TestApp(Platform, new Size(400, 600));
        }

        public void Dispose() => TestApp.Dispose();

        private void RunFrame() => TestApp.RunFrame(Time);

        private void Post(Action change) => TestApp.App.UiQueue.Post(_ => change(), null);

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
                ui.NextMaxWidth(FieldWidth);

                using (ui.Column())
                {
                    build(ui);
                }
            };

            RunFrame();
        }

        private bool AddField(Ui ui, string name, bool canSubmit = false, string placeholder = "", [CallerLineNumber] int line = 0)
        {
            var text = Texts.GetValueOrDefault(name, "");
            var isSubmitted = false;

            var isChanged = canSubmit
                ? ui.TextField(name, ref text, out isSubmitted, placeholder, line: line)
                : ui.TextField(name, ref text, placeholder, line: line);

            Controls[name] = (Control)ui.Nodes[^1];
            Texts[name] = text;

            if (isChanged)
            {
                Results.Add($"{name}={text}");
            }

            if (isSubmitted)
            {
                Results.Add($"{name} submitted");
            }

            return isChanged;
        }

        private bool AddButton(Ui ui, string name, [CallerLineNumber] int line = 0)
        {
            var isClicked = ui.Button(name, line: line);
            Controls[name] = (Control)ui.Nodes[^1];

            if (isClicked)
            {
                Results.Add(name);
            }

            return isClicked;
        }

        /// <summary>Shows a focused field, with the caret at the end of the text.</summary>
        private void ShowField(string text = "")
        {
            Texts["First"] = text;

            Show(ui =>
            {
                AddField(ui, "First");
                AddField(ui, "Second");
                AddButton(ui, "Button");
            });

            Input.Click(Field);
            Input.Type(SDLK_END);
            RunFrame();
            Results.Clear();
        }

        /// <summary>Plays keys such as "Shift+Left", and typed text in quotes, which has no spaces.</summary>
        private void Play(string keys)
        {
            foreach (var step in keys.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                if (step[0] == '\'')
                {
                    Input.TypeText(step.Trim('\''));
                    continue;
                }

                var parts = step.Split('+');
                var modifiers = SDL_KMOD_NONE;

                foreach (var modifier in parts[..^1])
                {
                    modifiers |= modifier == "Shift" ? SDL_KMOD_LSHIFT : SDL_KMOD_LCTRL;
                }

                Input.Type(Enum.Parse<SDL_Keycode>($"SDLK_{parts[^1].ToUpperInvariant()}"), modifiers);
            }
        }

        private async Task AssertText(string expected, string name = "First") => await Assert.That(Texts[name]).IsEqualTo(expected);

        private async Task AssertResults(string expected) => await Assert.That(string.Join(", ", Results)).IsEqualTo(expected);

        /// <summary>Gets the filled boxes and lines of a color.</summary>
        private DrawRect[] GetBoxes(Color color)
        {
            var pixel = color.R | (uint)color.G << 8 | (uint)color.B << 16 | 0xFF000000;
            return [.. TestApp.App.Windows[0].Content.DrawList.Rects.ToArray().Where(rect => rect.Texture == TextureKind.None && rect.TopLeftColor == pixel)];
        }

        /// <summary>Gets the places of all painted glyphs in the window.</summary>
        private Vector4[] GetGlyphs()
            => [.. TestApp.App.Windows[0].Content.DrawList.Rects.ToArray().Where(static rect => rect.Texture == TextureKind.Glyph).Select(static rect => rect.Place)];

        /// <summary>Gets the lines below the composed text that have a height in pixels.</summary>
        private DrawRect[] GetLines(int height)
            => [.. GetBoxes(Theme.Current.Contrast).Where(box => box.Place.Z - box.Place.X > 1 && box.Place.W - box.Place.Y == height)];

        /// <summary>Gets a point in the window over the text, at a distance from the start of the shown text.</summary>
        private Point GetPoint(int x) => new(Field.Place.X + 8 + x, Field.Place.Y + Field.Place.Height / 2);

        [Test]
        public async Task EachChangeIsReportedOnce()
        {
            ShowField();

            Input.TypeText("a b");
            RunFrame();
            RunFrame();

            await AssertResults("First=a, First=a , First=a b");
        }

        // The last key marks the caret, or replaces the selection
        [Test]
        [Arguments("one two", "Left 'x'", "one twxo")]
        [Arguments("one two", "Left Left Right 'x'", "one twxo")]
        [Arguments("one two", "Home 'x'", "xone two")]
        [Arguments("one two", "Home End 'x'", "one twox")]
        [Arguments("one two", "Ctrl+Left 'x'", "one xtwo")]
        [Arguments("one two", "Home Ctrl+Right 'x'", "one xtwo")]
        [Arguments("a/b-c  d", "Home Ctrl+Right 'x'", "a/b-xc  d")]
        [Arguments("a/b-c  d", "Ctrl+Left Ctrl+Left Ctrl+Left 'x'", "xa/b-c  d")]
        [Arguments("one two", "Shift+Left Shift+Left 'x'", "one tx")]
        [Arguments("one two", "Shift+Home 'x'", "x")]
        [Arguments("one two", "Home Shift+End 'x'", "x")]
        [Arguments("one two", "Ctrl+Shift+Left 'x'", "one x")]
        [Arguments("one two", "Shift+Left Shift+Left Left 'x'", "one txwo")]
        [Arguments("one two", "Home Shift+Right Shift+Right Right 'x'", "onxe two")]
        [Arguments("one two", "Ctrl+A 'x'", "x")]
        [Arguments("one two", "Backspace Backspace", "one t")]
        [Arguments("one two", "Home Delete Delete", "e two")]
        [Arguments("one two", "Ctrl+Backspace", "one ")]
        [Arguments("one two", "Home Ctrl+Delete", "two")]
        [Arguments("one two", "Shift+Left Shift+Left Backspace", "one t")]
        [Arguments("one two", "Shift+Left Shift+Left Delete", "one t")]
        [Arguments("one two", "Home Left Backspace End Right Delete", "one two")]
        public async Task KeysMoveSelectAndDelete(string text, string keys, string expected)
        {
            ShowField(text);
            Play(keys);
            RunFrame();
            await AssertText(expected);
        }

        [Test]
        [Arguments("a👍🏽b", "Left Left 'x'", "ax👍🏽b")]
        [Arguments("a👍🏽b", "Left Backspace", "ab")]
        [Arguments("a👍🏽b", "Home Right Delete", "ab")]
        [Arguments("ne\u0301", "Backspace", "n")]
        [Arguments("a日本", "Left 'x'", "a日x本")]
        [Arguments("aか\u3099", "Ctrl+Backspace", "a")]
        [Arguments("aか\u3099", "Ctrl+Left 'x'", "axか\u3099")]
        [Arguments("か\u3099き", "Home Ctrl+Right 'x'", "か\u3099xき")]
        [Arguments("a㊙\uFE0F", "Ctrl+Backspace", "a")]
        public async Task KeysNeverStopInsideOfACharacter(string text, string keys, string expected)
        {
            ShowField(text);
            Play(keys);
            RunFrame();
            await AssertText(expected);
        }

        [Test]
        public async Task AltGrTypes()
        {
            ShowField("one");

            // Ctrl+A alone would select all. Some people hold Ctrl and Alt in place of AltGr.
            Input.PressKey(SDLK_A, SDL_KMOD_LCTRL | SDL_KMOD_LALT);
            Input.SendText("ą");
            RunFrame();
            await AssertText("oneą");

            TestApp.Window.HasAltGr = true;
            Input.PressKey(SDLK_RALT, SDL_KMOD_RALT);
            Input.PressKey(SDLK_BACKSPACE);
            Input.PressKey(SDLK_A, SDL_KMOD_RALT);
            Input.SendText("ą");
            RunFrame();
            await AssertText("oneą");
        }

        [Test]
        public async Task HeldKeysRepeatOnlySteps()
        {
            ShowField("one two");

            Hold(SDLK_BACKSPACE);
            RunFrame();
            await AssertText("one t");

            Hold(SDLK_Z, SDL_KMOD_LCTRL);
            RunFrame();
            await AssertText("one two");

            // The copy happens once, and not again with the next selection
            Play("Ctrl+A Ctrl+C");
            RunFrame();
            Play("End Ctrl+Shift+Left");
            Input.PressKey(SDLK_C, SDL_KMOD_LCTRL, isRepeat: true);
            RunFrame();
            await Assert.That(Platform.CopiedText).IsEqualTo("one two");

            // Presses a key that repeats once
            void Hold(SDL_Keycode key, SDL_Keymod modifiers = SDL_KMOD_NONE)
            {
                Input.PressKey(key, modifiers);
                Input.PressKey(key, modifiers, isRepeat: true);
            }
        }

        // As the text box of Windows does
        [Test]
        [Arguments("", "'hello' Ctrl+Z", "")]
        [Arguments("", "'hello' Ctrl+Z Ctrl+Z", "hello")]
        [Arguments("", "'hello' Ctrl+Z Ctrl+Z 'x'", "x")]
        [Arguments("", "'hello' Left Right 'ab' Ctrl+Z", "")]
        [Arguments("", "'hello' Home 'ab' Ctrl+Z", "hello")]
        [Arguments("hello", "Backspace Backspace Ctrl+Z", "hello")]
        [Arguments("hello", "Backspace Backspace Ctrl+Z 'x'", "helx")]
        [Arguments("hello", "Backspace Backspace Ctrl+Z Ctrl+Z", "hel")]
        [Arguments("hello", "'ab' Backspace Ctrl+Z", "helloab")]
        [Arguments("hello", "'ab' Backspace Backspace Backspace Ctrl+Z", "helloab")]
        [Arguments("hello", "Backspace Backspace 'xy' Ctrl+Z", "hello")]
        [Arguments("hello", "Home Delete Delete Ctrl+Z", "hello")]
        [Arguments("hello", "Shift+Home 'xy' Ctrl+Z", "hello")]
        [Arguments("hello", "Shift+Home 'xy' Ctrl+Z Ctrl+Z 'z'", "z")]
        [Arguments("hello", "Home Ctrl+Z 'x'", "xhello")]
        [Arguments("hello", "Ctrl+Z 'x'", "hellox")]
        [Arguments("hello", "'x' Ctrl+Z Ctrl+Y", "hello")]
        public async Task UndoTakesTheLastChangeBack(string text, string keys, string expected)
        {
            ShowField(text);
            Play(keys);
            RunFrame();
            await AssertText(expected);
        }

        [Test]
        public async Task TextFromCodeIsNoChangeAndCanNotBeUndone()
        {
            ShowField();
            Play("'abc'");
            RunFrame();
            Results.Clear();

            Change(() => Texts["First"] = "from code");
            Play("Ctrl+Z");
            RunFrame();
            await AssertText("from code");
            await AssertResults("");

            Play("'x'");
            RunFrame();
            await AssertResults("First=from codex");
        }

        [Test]
        public async Task ViewCanRefuseAChange()
        {
            Texts["First"] = "same";

            Show(ui =>
            {
                AddField(ui, "First");
                Texts["First"] = "same";
            });

            Input.Click(Field);
            Input.TypeText("x");
            RunFrame();
            Input.TypeText("y");
            RunFrame();

            // Each change begins with the text of the view
            await AssertResults("First=samex, First=samey");
        }

        [Test]
        public async Task PasteReplacesTheSelectionAndLineBreaks()
        {
            ShowField("one two");
            Input.ClipboardText = "a\r\nb\nc 👍🏽";
            Play("Shift+Left Shift+Left Shift+Left Ctrl+V");
            RunFrame();
            await AssertResults("First=one a b c 👍🏽");

            Play("Ctrl+Z Shift+Insert");
            RunFrame();
            await AssertText("one a b c 👍🏽");

            // Without a text on the clipboard, the selection stays
            Results.Clear();
            Input.ClipboardText = "";
            Play("Ctrl+A Ctrl+V");
            RunFrame();
            await AssertResults("");
        }

        [Test]
        public async Task PasteLandsInTheFieldThatHadTheFocus()
        {
            ShowField();
            Input.ClipboardText = "pasted";

            // The focus moves in the same frame
            Play("Ctrl+V Tab");
            Input.ClipboardText = "later";
            RunFrame();
            await AssertText("pasted");
            await AssertText("", "Second");

            Play("Ctrl+V Tab");
            Input.Click(Controls["Button"]);
            Play("Ctrl+V");
            RunFrame();
            await AssertText("later", "Second");

            // A button takes no text
            Play("Ctrl+V");
            RunFrame();
            await AssertText("pasted");
            await AssertText("later", "Second");
        }

        [Test]
        public async Task PasteThatMovesTheFocusStaysInItsField()
        {
            var second = new Page();

            Show(ui =>
            {
                if (AddField(ui, "First"))
                {
                    second.FocusMain();
                }

                using (ui.Page(second))
                {
                    ui.NextIsMain();
                    AddField(ui, "Second");
                }
            });

            Input.Click(Field);
            RunFrame();
            Input.ClipboardText = "pasted";
            Play("Ctrl+V 'x'");
            RunFrame();

            await AssertResults("First=pasted, Second=x");
        }

        [Test]
        public async Task CopyAndCutTakeTheSelection()
        {
            ShowField("one two");

            Play("Ctrl+C Ctrl+X Shift+Delete");
            RunFrame();
            await Assert.That(Platform.CopiedText).IsNull();
            await AssertText("one two");

            Play("Ctrl+Shift+Left Ctrl+C");
            RunFrame();
            await Assert.That(Platform.CopiedText).IsEqualTo("two");

            Play("Shift+Home Ctrl+Insert");
            RunFrame();
            await Assert.That(Platform.CopiedText).IsEqualTo("one two");
            await AssertResults("");

            Play("Home Shift+Right Ctrl+X");
            RunFrame();
            await Assert.That(Platform.CopiedText).IsEqualTo("o");

            Play("Shift+Right Shift+Delete");
            RunFrame();
            await Assert.That(Platform.CopiedText).IsEqualTo("n");
            await AssertText("e two");
        }

        [Test]
        public async Task ClickPlacesTheCaretAndDragSelects()
        {
            ShowField("iiiiiiiiii");
            var end = Platform.CaretPlace!.Value.X - GetPoint(0).X;
            var character = end / 10f;

            Input.MoveTo(GetPoint((int)(character * 2.2f)));
            Input.Press();
            Input.Release();
            Input.TypeText("x");
            RunFrame();
            await AssertText("iixiiiiiiii");

            Texts["First"] = "abcdefghij";
            RunFrame();
            end = GetEnd();

            Input.MoveTo(GetPoint(1));
            Input.Press();
            Input.MoveTo(GetPoint(end + 100));
            Input.Release();
            Input.MoveTo(GetPoint(20));
            Input.TypeText("x");
            RunFrame();
            await AssertText("x");

            // The width of the text, from the caret at the end
            int GetEnd()
            {
                Play("End");
                RunFrame();
                return Platform.CaretPlace!.Value.X - GetPoint(0).X;
            }
        }

        [Test]
        public async Task ShiftAndClickExtendsTheSelection()
        {
            ShowField("abcdef");
            Play("Home Right");
            Input.Held = SDL_KMOD_RSHIFT;
            Input.MoveTo(GetPoint(150));
            Input.Press();
            Input.Release();
            Input.TypeText("x");
            RunFrame();
            await AssertText("ax");
        }

        [Test]
        [Arguments(0.5, 0, "xtwo three")]
        [Arguments(0.51, 0, "xone two three")]
        [Arguments(0.1, 3, "xone two three")]
        public async Task DoubleClickSelectsAWordInTheTimeOfTheSystem(double seconds, int distance, string expected)
        {
            ShowField("one two three");

            Input.MoveTo(GetPoint(1));
            Input.Press();
            Input.Release();
            Input.Time += TimeSpan.FromSeconds(seconds);
            Input.MoveTo(GetPoint(1) + new Size(0, distance));
            Input.Press();
            Input.MoveTo(GetPoint(2));
            Input.Release();
            Input.TypeText("x");
            RunFrame();

            // The space behind a word belongs to that word
            await AssertText(expected);
        }

        [Test]
        public async Task DoubleClickSelectsTheCharacterUnderThePointer()
        {
            ShowField("日本語");
            var character = (Platform.CaretPlace!.Value.X - GetPoint(0).X) / 3f;

            // The next character starts closer
            Input.MoveTo(GetPoint((int)(character * 0.8f)));
            DoubleClick();
            Input.TypeText("x");
            RunFrame();
            await AssertText("x本語");
        }

        // The words have five characters each, with their space
        [Test]
        [Arguments(true, false, 201)]
        [Arguments(false, false, 201)]
        [Arguments(true, true, 196)]
        [Arguments(false, true, 196)]
        public async Task ClickOnThePaddingCountsForTheVisibleText(bool isRight, bool isDouble, int expectedLength)
        {
            ShowField(string.Concat(Enumerable.Repeat("word ", 40)));
            var x = Field.Place.X;

            if (isRight)
            {
                Play("Home");
                x = Field.Place.Right - 1;
            }

            RunFrame();
            Input.MoveTo(new Point(x, GetPoint(0).Y));

            if (isDouble)
            {
                DoubleClick();
            }
            else
            {
                Input.Press();
            }

            // No input arrives while the button is held
            for (var i = 0; i < 5; i++)
            {
                RunFrame();
                Time += TimeSpan.FromMilliseconds(50);
            }

            // A hand never holds the mouse still
            Input.MoveTo(new Point(x, GetPoint(0).Y + 1));
            Input.Release();
            Input.TypeText("x");
            RunFrame();
            await Assert.That(Texts["First"].Length).IsEqualTo(expectedLength);
        }

        [Test]
        public async Task TextCanGetShorterDuringADragByWords()
        {
            ShowField("one two");
            Input.MoveTo(GetPoint(FieldWidth / 2));
            DoubleClick();
            Play("Ctrl+A Backspace");
            RunFrame();
            Input.MoveTo(GetPoint(0));
            Input.Release();
            Input.TypeText("x");
            RunFrame();
            await AssertText("x");
        }

        /// <summary>Clicks twice, and holds the button of the second click.</summary>
        private void DoubleClick()
        {
            Input.Press();
            Input.Release();
            Input.Press();
        }

        [Test]
        public async Task ThirdClickPlacesTheCaret()
        {
            ShowField("one two");

            for (var i = 0; i < 3; i++)
            {
                Input.MoveTo(GetPoint(0));
                Input.Press();
                Input.Release();
            }

            Input.TypeText("x");
            RunFrame();
            await AssertText("xone two");
        }

        [Test]
        public async Task DragAfterADoubleClickSelectsWords()
        {
            ShowField("one two three");
            Play("Home Ctrl+Right Right");
            RunFrame();
            var insideOfSecond = Platform.CaretPlace!.Value.X - GetPoint(0).X;

            Input.MoveTo(GetPoint(insideOfSecond));
            Input.Press();
            Input.Release();
            Input.Press();
            Input.MoveTo(GetPoint(1));
            Input.Release();
            Input.TypeText("x");
            RunFrame();
            await AssertText("xthree");
        }

        [Test]
        public async Task ClicksOnTwoFieldsAreNoDoubleClick()
        {
            ShowField("one two");
            Texts["Second"] = "one two";
            RunFrame();

            var edge = new Point(GetPoint(1).X, Field.Place.Bottom - 1);
            Input.MoveTo(edge);
            Input.Press();
            Input.Release();
            Input.MoveTo(edge + new Size(0, 1));
            Input.Press();
            Input.Release();
            Input.TypeText("x");
            RunFrame();

            await AssertText("one two");
            await AssertText("xone two", "Second");
        }

        [Test]
        public async Task PointerHeldBesideTheFieldScrolls()
        {
            ShowField(new string('a', 100));
            Play("Home");
            RunFrame();
            var start = GetPoint(0).X;

            Input.MoveTo(GetPoint(0));
            Input.Press();
            Input.MoveTo(new Point(Field.Place.Right + 5, 0));
            RunFrame();

            // No input arrives any more
            for (var i = 0; i < 200; i++)
            {
                Time += TimeSpan.FromMilliseconds(50);
                RunFrame();
            }

            await Assert.That(TestApp.App.Windows[0].Content.PointerShape).IsEqualTo(PointerShape.Text);
            await Assert.That(Platform.CaretPlace!.Value.Right).IsEqualTo(start + FieldWidth - 16);
            Input.Release();
            Input.TypeText("x");
            RunFrame();
            await AssertText("x");
        }

        [Test]
        public async Task CaretStaysInTheField()
        {
            ShowField(new string('m', 100));
            var left = GetPoint(0).X;
            var right = left + FieldWidth - 16;
            await Assert.That(Platform.CaretPlace!.Value.Right).IsEqualTo(right);

            Play("Left");
            RunFrame();
            await Assert.That(Platform.CaretPlace!.Value.Right).IsLessThan(right);

            Play("Home");
            RunFrame();
            await Assert.That(Platform.CaretPlace!.Value.X).IsEqualTo(left);

            // A shorter text leaves no free space at the right
            Play("End Ctrl+Shift+Left 'mm'");
            RunFrame();
            await Assert.That(Platform.CaretPlace!.Value.X).IsLessThan(left + 40);

            // The caret is painted inside of the clip
            var caret = GetBoxes(Theme.Current.Contrast).Single();
            await Assert.That(caret.Clip.X <= caret.Place.X && caret.Clip.Z >= caret.Place.Z).IsTrue();
        }

        [Test]
        public async Task FieldWithoutTheFocusShowsTheStart()
        {
            Texts["First"] = "materials/de_inferno/brick/inferno_brick_01.vmat_c";

            Show(ui =>
            {
                AddField(ui, "First");
                AddButton(ui, "Button");
            });

            var atRest = GetGlyphs();

            Input.Click(Field);
            Play("End");
            RunFrame();
            await Assert.That(GetGlyphs().SequenceEqual(atRest)).IsFalse();

            Input.Click(Controls["Button"]);
            RunFrame();
            await Assert.That(GetGlyphs().SequenceEqual(atRest)).IsTrue();
        }

        [Test]
        public async Task PlaceholderShowsUntilThereIsAText()
        {
            Show(ui => AddField(ui, "First", placeholder: "Name"));
            await Assert.That(GetGlyphs()).Count().IsEqualTo(4);

            Input.Click(Field);
            RunFrame();
            await Assert.That(GetGlyphs()).Count().IsEqualTo(4);

            Play("'x'");
            RunFrame();
            await Assert.That(GetGlyphs()).Count().IsEqualTo(1);

            Play("Backspace");
            RunFrame();
            await Assert.That(GetGlyphs()).Count().IsEqualTo(4);
            await AssertText("");
        }

        [Test]
        public async Task TabSelectsAllAndAClickDoesNot()
        {
            ShowField("one");
            Change(() => Texts["Second"] = "two");
            Play("Tab 'x' Shift+Tab 'y'");
            RunFrame();
            await AssertText("x", "Second");
            await AssertText("y");

            Input.Click(Controls["Second"]);
            Play("End 'z'");
            RunFrame();
            await AssertText("xz", "Second");
        }

        [Test]
        public async Task FocusShowsAfterAClickWithCaretAndSelection()
        {
            ShowField("one");
            var theme = Theme.Current;

            await Assert.That(Field.Look.HasFocusRing).IsTrue();
            await Assert.That(GetBoxes(theme.Contrast)).Count().IsEqualTo(1);
            await Assert.That(GetBoxes(theme.Accent)).IsEmpty();

            Play("Shift+Home");
            RunFrame();
            await Assert.That(GetBoxes(theme.Accent)).Count().IsEqualTo(1);

            // An inactive window shows neither, and keeps both
            Input.Send(SDL_EventType.SDL_EVENT_WINDOW_FOCUS_LOST);
            RunFrame();
            await Assert.That(GetBoxes(theme.Contrast)).IsEmpty();
            await Assert.That(GetBoxes(theme.Accent)).IsEmpty();

            Input.Send(SDL_EventType.SDL_EVENT_WINDOW_FOCUS_GAINED);
            Play("'x'");
            RunFrame();
            await AssertText("x");

            Input.Click(Controls["Button"]);
            RunFrame();
            await Assert.That(Field.Look.HasFocusRing).IsFalse();
            await Assert.That(GetBoxes(theme.Contrast)).IsEmpty();
        }

        [Test]
        public async Task CaretBlinksInTheTimeOfTheSystem()
        {
            var second = TimeSpan.FromSeconds(1);

            // The tooltip shows at once, and needs no frame later
            Platform.InputSettings = Platform.InputSettings with { CaretBlinkTime = second, HoverTime = TimeSpan.Zero };
            ShowField();

            var shown = new List<bool>();

            for (var i = 0; i < 4; i++)
            {
                shown.Add(GetBoxes(Theme.Current.Contrast).Length == 1);
                await Assert.That(TestApp.App.Windows[0].Content.WakeTime).IsEqualTo((i + 1) * second);
                Time += second;
                RunFrame();
            }

            await Assert.That(string.Join(' ', shown)).IsEqualTo("True False True False");

            // The caret shows again with each input
            Time += second;
            Play("'x'");
            RunFrame();
            await Assert.That(GetBoxes(Theme.Current.Contrast)).Count().IsEqualTo(1);

            // An inactive window sleeps
            Input.Send(SDL_EventType.SDL_EVENT_WINDOW_FOCUS_LOST);
            RunFrame();
            await Assert.That(TestApp.App.Windows[0].Content.WakeTime).IsNull();
        }

        [Test]
        public async Task FocusFromCodeSelectsAllAndBlinks()
        {
            var page = new Page();
            Texts["First"] = "name";
            Platform.InputSettings = Platform.InputSettings with { CaretBlinkTime = TimeSpan.FromSeconds(1) };

            Show(ui =>
            {
                using (ui.Page(page))
                {
                    ui.NextIsMain();
                    AddField(ui, "First");
                }
            });

            Change(page.FocusMain);
            await Assert.That(TestApp.App.Windows[0].Content.WakeTime).IsEqualTo(TimeSpan.FromSeconds(1));

            Play("'x'");
            RunFrame();
            await AssertText("x");
        }

        [Test]
        public async Task EnterSubmitsAndEscapePassesOn()
        {
            Texts["Submits"] = Texts["First"] = "text";

            Show(ui =>
            {
                AddField(ui, "Submits", canSubmit: true);
                AddField(ui, "First");
            });

            Input.Click(Controls["Submits"]);
            Play("Return Escape");
            Input.PressKey(SDLK_RETURN);
            Input.PressKey(SDLK_RETURN, isRepeat: true);
            RunFrame();
            RunFrame();
            await AssertResults("Submits submitted, Submits submitted");

            Input.Click(Field);
            Play("Return Escape");
            RunFrame();
            await AssertResults("Submits submitted, Submits submitted");
            await Assert.That(Field.IsFocused).IsTrue();
            await AssertText("text", "Submits");
            await AssertText("text");
        }

        [Test]
        public async Task DisabledFieldTakesNoInput()
        {
            var isDisabled = true;
            Texts["First"] = "text";

            Show(ui =>
            {
                using (ui.Disable(isDisabled))
                {
                    AddField(ui, "First");
                }
            });

            Input.Click(Field);
            Play("Tab 'x'");
            RunFrame();
            await AssertText("text");
            await Assert.That(Platform.CaretPlace).IsNull();
            await Assert.That(Platform.PointerShape).IsEqualTo(PointerShape.Arrow);
            await Assert.That(Field.Look).IsEqualTo(new ControlLook(ControlState.Disabled));

            Change(() => isDisabled = false);
            await Assert.That(Platform.PointerShape).IsEqualTo(PointerShape.Text);
        }

        [Test]
        public async Task ComposedTextShowsAtTheCaretUntilItIsComplete()
        {
            ShowField("ab");
            Play("Left");
            RunFrame();
            var before = Platform.CaretPlace!.Value;
            var glyphs = GetGlyphs().Length;

            Input.Compose("xyz", 1, 0);
            RunFrame();
            await Assert.That(GetGlyphs()).Count().IsEqualTo(glyphs + 3);
            await Assert.That(Platform.CaretPlace!.Value.X).IsGreaterThan(before.X);
            await AssertResults("");

            // The line below the composed text begins at the old caret
            await Assert.That(GetLines(height: 1).Single().Place.X).IsEqualTo(before.X);
            await Assert.That(GetLines(height: 2)).IsEmpty();

            // These keys belong to the input method
            Play("Return Escape Tab Left Backspace Space Ctrl+A");
            RunFrame();
            await Assert.That(Field.IsFocused).IsTrue();
            await AssertResults("");

            Input.SendText("日本");
            Input.Compose("");
            Play("'c'");
            RunFrame();
            await AssertResults("First=a日本b, First=a日本cb");
            await Assert.That(Platform.ClearedCompositions).IsEqualTo(0);

            Input.Compose("xyz");
            Input.Compose("");
            RunFrame();
            await AssertText("a日本cb");
        }

        [Test]
        public async Task ConvertedPartHasAThickerLine()
        {
            ShowField("a");

            // The emoji is one code point, and two characters in UTF-16
            Input.Compose("👍かき", 1, 1);
            RunFrame();

            var line = GetLines(height: 1).Single().Place;
            var converted = GetLines(height: 2).Single().Place;
            await Assert.That(converted.X).IsGreaterThan(line.X);
            await Assert.That(converted.Z).IsLessThan(line.Z);
            await Assert.That(Platform.CaretPlace!.Value.X).IsEqualTo((int)converted.X);
        }

        [Test]
        public async Task ComposedTextReplacesTheSelection()
        {
            ShowField("one two");
            Play("Ctrl+Shift+Left");
            Input.Compose("k");
            Input.Compose("か");
            Input.SendText("か");
            Input.Compose("");
            RunFrame();
            await AssertResults("First=one , First=one か");
        }

        [Test]
        public async Task LostFocusCommitsBeforeTheClickThatTakesIt()
        {
            ShowField("a");
            Input.Compose("か");
            RunFrame();

            Input.Click(Controls["Button"]);
            RunFrame();
            await AssertResults("First=aか, Button");
            await Assert.That(Platform.ClearedCompositions).IsEqualTo(1);
            await Assert.That(Platform.CaretPlace).IsNull();

            // A click into the same field also completes the text
            Input.Click(Field);
            Play("End");
            Input.Compose("き");
            RunFrame();
            Input.MoveTo(GetPoint(0));
            Input.Press();
            Input.Release();
            Play("'x'");
            RunFrame();
            await AssertText("xaかき");
        }

        [Test]
        public async Task LostWindowCommits()
        {
            ShowField("a");
            Input.Compose("か");
            Input.Send(SDL_EventType.SDL_EVENT_WINDOW_FOCUS_LOST);
            Input.Compose("");
            RunFrame();
            await AssertResults("First=aか");
        }

        [Test]
        public async Task FieldThatALostFocusOpensOrClosesCountsForTheClick()
        {
            var isOpen = true;

            Show(ui =>
            {
                if (AddField(ui, "First"))
                {
                    isOpen = false;
                }

                if (isOpen)
                {
                    AddButton(ui, "Closed");
                }
            });

            Input.Click(Field);
            Input.Compose("か");
            RunFrame();
            Input.Click(Controls["Closed"]);
            RunFrame();
            await AssertResults("First=か");
        }

        [Test]
        public async Task PageThatIsGoneGetsTheLastChange()
        {
            var isShown = true;
            var page = new Page(ui => AddField(ui, "First"));

            Show(ui =>
            {
                if (isShown)
                {
                    using (ui.Page(page))
                    {
                        page.Build!(ui);
                    }
                }

                AddButton(ui, "Button");
            });

            Input.Click(Field);
            Input.Compose("か");
            RunFrame();
            await AssertResults("");

            // As a file that a job opens in place of the page
            Change(() => isShown = false);
            RunFrame();
            await AssertResults("First=か");
            await Assert.That(Platform.ClearedCompositions).IsEqualTo(1);
            await Assert.That(Platform.CaretPlace).IsNull();
            await Assert.That(GetBoxes(Theme.Current.AppSoft)).IsEmpty();

            Play("Tab Return");
            RunFrame();
            await AssertResults("First=か, Button");
        }

        [Test]
        public async Task RemovedFieldDropsTheIncompleteText()
        {
            var isShown = true;

            Show(ui =>
            {
                if (isShown)
                {
                    AddField(ui, "First");
                }

                AddField(ui, "Second");
            });

            Input.Click(Field);
            Input.TypeText("a");
            Input.Compose("か");
            RunFrame();
            Change(() => isShown = false);
            Change(() => isShown = true);
            await AssertResults("First=a");
            await AssertText("a");
        }

        [Test]
        public async Task SpaceAndLettersTypeAndDoNothingElse()
        {
            ShowField();
            Input.TypeText(" a");
            Input.ReleaseKey(SDLK_SPACE);
            RunFrame();
            await AssertResults("First= , First= a");
            await Assert.That(Field.Look.State).IsEqualTo(ControlState.Hovered);
        }

        [Test]
        public async Task FieldGrowsAndIsAsHighAsAButton()
        {
            Show(ui =>
            {
                using (ui.Form())
                {
                    using (ui.Row("Name:"))
                    {
                        AddField(ui, "First");
                    }

                    using (ui.Row("Longer name:"))
                    {
                        AddField(ui, "Second");
                        AddButton(ui, "Button");
                    }
                }
            });

            var first = Field.Place;
            var second = Controls["Second"].Place;
            var button = Controls["Button"].Place;

            await Assert.That(first.X).IsEqualTo(second.X);
            await Assert.That(first.Right).IsEqualTo(FieldWidth);
            await Assert.That(button.Right).IsEqualTo(FieldWidth);
            await Assert.That(second.Height).IsEqualTo(button.Height);
            await Assert.That(second.Y).IsEqualTo(button.Y);
        }

        [Test]
        public void RepeatedFrameWithTheFocusAllocatesNothing()
        {
            Platform.InputSettings = Platform.InputSettings with { CaretBlinkTime = TimeSpan.FromSeconds(1) };
            ShowField("one two three");
            Play("Ctrl+Shift+Left");
            Input.Compose("か");

            do
            {
                RunFrame();
            }
            while (!TestApp.App.Fonts.IsIdle);

            RepeatedFrame.AllocatesNothing(() =>
            {
                Time += TimeSpan.FromSeconds(1);
                RunFrame();
            });
        }
    }
}
