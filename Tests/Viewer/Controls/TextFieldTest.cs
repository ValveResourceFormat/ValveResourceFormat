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

        private TestInput Input => TestApp.Input;

        private Control Field => Controls["First"];

        public TextFieldTest()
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
                ui.NextMaxWidth(FieldWidth);

                using (ui.Column())
                {
                    build(ui);
                }
            };

            RunFrame();
        }

        private bool AddField(Ui ui, string name, [CallerLineNumber] int line = 0)
        {
            var text = Texts.GetValueOrDefault(name, "");
            var isChanged = ui.TextField(name, ref text, line: line);

            Controls[name] = (Control)ui.Nodes[^1];
            Texts[name] = text;

            if (isChanged)
            {
                Results.Add($"{name}={text}");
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

        /// <summary>Counts the painted glyphs in the window.</summary>
        private int CountGlyphs() => TestApp.Content.DrawList.Rects.ToArray().Count(static rect => rect.Texture == TextureKind.Glyph);

        /// <summary>Gets a point in the window over the text, at a distance from the start of the shown text.</summary>
        private Point GetPoint(int x) => new(Field.ContentPlace.X + x, Field.Place.Y + Field.Place.Height / 2);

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

        // As the text box of Windows does, except that a change after an undo is a new one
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
        [Arguments("", "'foo' Ctrl+Z 'bar' Ctrl+Z", "")]
        [Arguments("abc", "'d' Ctrl+Z Backspace Ctrl+Z", "abc")]
        [Arguments("abc", "Backspace Ctrl+Z End 'd' Ctrl+Z", "abc")]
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

            TestApp.Run(() => Texts["First"] = "from code");
            Play("Ctrl+Z");
            RunFrame();
            await AssertText("from code");
            await AssertResults("");

            Play("'x'");
            RunFrame();
            await AssertResults("First=from codex");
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
        public async Task PasteOfTheMenuStaysInItsFieldWhenTheFocusMoves()
        {
            Platform.ClipboardText = "pasted";
            ShowField("one two");
            Input.Click(GetPoint(1), SDLButton.SDL_BUTTON_RIGHT);
            RunFrame();

            // The platform sends the text only after the frame
            Input.Click(TestApp.Find("Paste"));
            Play("Tab 'x'");
            RunFrame();
            RunFrame();

            await AssertText("pastedone two");
            await AssertText("x", "Second");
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

            // The clipboard still has another text during the frame of the copy
            Input.ClipboardText = "old";
            Play("End Ctrl+Shift+Left Ctrl+C End Ctrl+V");
            RunFrame();
            await AssertText("e twotwo");
        }

        [Test]
        public async Task ComposedTextShowsAtTheCaretUntilItIsComplete()
        {
            ShowField("ab");
            Play("Left");
            RunFrame();
            var before = Platform.CaretPlace!.Value;
            var glyphs = CountGlyphs();

            Input.Compose("xyz", 1, 0);
            RunFrame();
            await Assert.That(CountGlyphs()).IsEqualTo(glyphs + 3);
            await Assert.That(Platform.CaretPlace!.Value.X).IsGreaterThan(before.X);
            await AssertResults("");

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
            Input.Click(GetPoint(0));
            Play("'x'");
            RunFrame();
            await AssertText("xaかき");
        }
    }
}
