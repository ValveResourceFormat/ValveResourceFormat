using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using SDL;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;
using ValveResourceFormat.UI.Syntax;
using ValveResourceFormat.UI.Text;
using static SDL.SDL_Keycode;
using static SDL.SDL_Keymod;

namespace Tests.Viewer
{
    /// <summary>Tests of the text viewer, from the event of SDL to the copied text.</summary>
    public sealed class TextViewerTest : IDisposable
    {
        private static readonly Size WindowSize = new(400, 300);

        private readonly TestPlatform Platform = new();
        private readonly TestApp TestApp;

        /// <summary>Text in the viewer, or null before the first one.</summary>
        private TextDocument? Document;

        private TimeSpan Time = TimeSpan.FromSeconds(100);

        private TestInput Input => TestApp.Input;

        private UiWindow Content => TestApp.Content;

        /// <summary>Size of a character in pixels.</summary>
        private Size Cell => TestApp.App.Fonts.GetCodeCell(new Scale(1).ToFontPixels(10));

        public TextViewerTest()
        {
            TestApp = new TestApp(Platform, WindowSize);
        }

        public void Dispose() => TestApp.Dispose();

        /// <summary>Shows a text in the whole window, and focuses the text.</summary>
        /// <param name="text">Text to show.</param>
        /// <param name="language">Language of the text, or null.</param>
        /// <param name="wraps">Whether long lines wrap.</param>
        /// <param name="jobs">Owner of the searches, or null for a viewer that finds nothing.</param>
        /// <param name="followsEnd">Whether the viewer scrolls to new lines.</param>
        private void Show(string text, SyntaxLanguage? language = null, bool wraps = false, JobOwner? jobs = null, bool followsEnd = false)
        {
            var page = new Page(jobs: jobs);

            TestApp.App.Windows[0].BuildContent = ui =>
            {
                using (ui.Page(page))
                {
                    ui.TextViewer("Text", Document!, fontSize: 10, wraps, followsEnd);
                }
            };

            Replace(text, language);
            Content.Act(Text, ControlAction.Focus);
            RunFrame();
        }

        /// <summary>Sets the text that the next build shows.</summary>
        private void SetText(string text, SyntaxLanguage? language = null) => Document = new TextDocument(new TextBlock(text.AsMemory(), language));

        /// <summary>Shows another text in the same viewer.</summary>
        private void Replace(string text, SyntaxLanguage? language = null)
        {
            SetText(text, language);
            Content.SetOutdated();
            RunFrame();
        }

        private ControlEntry Text => TestApp.FindEntry("Text", Role.TextField);

        /// <param name="seconds">Time since the last frame. After a second, every press is a click of its own, and no transition runs any more.</param>
        private void RunFrame(double seconds = 1)
        {
            Time += TimeSpan.FromSeconds(seconds);
            Input.Time = Time;
            TestApp.RunFrame(Time);
        }

        private void PressKey(SDL_Keycode key, SDL_Keymod modifiers = SDL_KMOD_NONE)
        {
            Input.Type(key, modifiers);
            RunFrame();
        }

        /// <summary>Copies the selection, or the line of the caret.</summary>
        private string? Copy()
        {
            Platform.CopiedText = null;
            PressKey(SDLK_C, SDL_KMOD_LCTRL);
            return Platform.CopiedText;
        }

        /// <summary>Gets the place of a character while nothing is scrolled, for a text with less than 10 lines.</summary>
        private Point GetPoint(int line, int column)
        {
            // The line numbers take a digit and a free cell
            var left = Cell.Width * 2 + Theme.FoldColumnWidth + Theme.Spacing;
            return new Point(left + column * Cell.Width + 1, line * Cell.Height + Cell.Height / 2);
        }

        private void Drag(Point from, Point to)
        {
            Input.MoveTo(from);
            Input.Press();
            Input.MoveTo(to);
            RunFrame();
            Input.Release();
            RunFrame();
        }

        [Test]
        public async Task CopyKeepsTabsAndLineBreaks()
        {
            Show("\tone\r\ntwo\n\nfour");

            await Assert.That(Copy()).IsEqualTo("\tone");

            PressKey(SDLK_A, SDL_KMOD_LCTRL);
            await Assert.That(Copy()).IsEqualTo("\tone\r\ntwo\n\nfour");

            // An empty line leaves the clipboard alone
            Input.Click(GetPoint(2, 0));
            RunFrame();
            await Assert.That(Copy()).IsNull();
        }

        [Test]
        public async Task MouseSelects()
        {
            Show("first line\nsecond line\nthird line");

            Drag(GetPoint(0, 6), GetPoint(1, 6));
            await Assert.That(Copy()).IsEqualTo("line\nsecond");

            Input.Held = SDL_KMOD_LSHIFT;
            Input.Click(GetPoint(2, 5));
            Input.Held = SDL_KMOD_NONE;
            RunFrame();
            await Assert.That(Copy()).IsEqualTo("line\nsecond line\nthird");

            // The line numbers select whole lines, also upwards
            Drag(new Point(5, GetPoint(1, 0).Y), new Point(5, GetPoint(0, 0).Y));
            await Assert.That(Copy()).IsEqualTo("first line\nsecond line");

            // A space beside a word counts as the word
            Input.Click(GetPoint(1, 6));
            Input.Click(GetPoint(1, 6));
            RunFrame();
            await Assert.That(Copy()).IsEqualTo("second");
        }

        [Test]
        public async Task FoldedLinesAreSkippedAndCopied()
        {
            Show("a\n{\n  b\n}\nc", SyntaxLanguage.KeyValues);
            PressKey(SDLK_DOWN);
            PressKey(SDLK_DOWN);

            // The caret leaves the block to the line below
            Content.Act(Text, ControlAction.Collapse, row: 1);
            RunFrame();
            await Assert.That(Copy()).IsEqualTo("c");

            PressKey(SDLK_UP);
            await Assert.That(Copy()).IsEqualTo("a");

            PressKey(SDLK_HOME);
            PressKey(SDLK_DOWN, SDL_KMOD_LSHIFT);
            await Assert.That(Copy()).IsEqualTo("a\n{\n  b\n}\n");

            // A click on the line that stays selects the block, and the selection survives opening it
            Input.Click(GetPoint(1, 0));
            RunFrame();
            Content.Act(Text, ControlAction.Expand, row: 1);
            RunFrame();
            await Assert.That(Copy()).IsEqualTo("{\n  b\n}");
        }

        [Test]
        [Arguments(0, 0, "a\n{\n  b\n  c\n}")]
        [Arguments(1, 0, "{\n  b\n  c\n}")]
        [Arguments(2, 1, "{\n  b\n  c\n}\nd")]
        public async Task SelectionThatBeganInAFoldedBlockExtendsOverTheWholeBlock(int row, int column, string expected)
        {
            Show("a\n{\n  b\n  c\n}\nd", SyntaxLanguage.KeyValues);
            Drag(GetPoint(3, 0), GetPoint(3, 3));
            Content.Act(Text, ControlAction.Collapse, row: 1);
            RunFrame();

            Input.Held = SDL_KMOD_LSHIFT;
            Input.Click(GetPoint(row, column));
            Input.Held = SDL_KMOD_NONE;
            RunFrame();
            await Assert.That(Copy()).IsEqualTo(expected);
        }

        [Test]
        public async Task KeyFoldsTheOuterBlockWhileSomethingIsSelected()
        {
            Show("x\n{\n  {\n  }\n  {\n    a\n  }\n}\ny", SyntaxLanguage.KeyValues);
            Drag(GetPoint(5, 0), GetPoint(5, 3));
            PressKey(SDLK_UP, SDL_KMOD_LCTRL | SDL_KMOD_LSHIFT);
            PressKey(SDLK_UP, SDL_KMOD_LCTRL | SDL_KMOD_LSHIFT);

            // The row below the outer block
            Input.Click(GetPoint(2, 0));
            RunFrame();
            await Assert.That(Copy()).IsEqualTo("y");
        }

        [Test]
        public async Task KeysFoldAndOpenBlocks()
        {
            Show("{\n  {\n    a\n  }\n  b\n}", SyntaxLanguage.KeyValues);
            PressKey(SDLK_DOWN);
            PressKey(SDLK_DOWN);

            PressKey(SDLK_UP, SDL_KMOD_LCTRL | SDL_KMOD_LSHIFT);
            await Assert.That(Copy()).IsEqualTo("  b");

            // The outer block is the whole text
            PressKey(SDLK_HOME);
            PressKey(SDLK_UP, SDL_KMOD_LCTRL | SDL_KMOD_LSHIFT);
            PressKey(SDLK_DOWN, SDL_KMOD_LCTRL | SDL_KMOD_LSHIFT);
            await Assert.That(Copy()).IsEqualTo("{");

            // The inner block is still folded
            PressKey(SDLK_HOME);
            PressKey(SDLK_DOWN);
            await Assert.That(Copy()).IsEqualTo("  b");

            PressKey(SDLK_HOME);
            PressKey(SDLK_DOWN, SDL_KMOD_LCTRL | SDL_KMOD_LSHIFT);
            await Assert.That(Copy()).IsEqualTo("  {");
        }

        [Test]
        public async Task WrappedLinesKeepTheTextAndTheFirstLine()
        {
            var line = string.Join(' ', Enumerable.Repeat("word", 100));
            Show(string.Join('\n', Enumerable.Repeat(line, 20)), wraps: true);

            // Down goes through the rows of the line, and End to the end of the line
            PressKey(SDLK_DOWN);
            PressKey(SDLK_END, SDL_KMOD_LSHIFT);
            var end = Copy()!;
            await Assert.That(line.EndsWith(end, StringComparison.Ordinal)).IsTrue();
            await Assert.That(end.Length).IsLessThan(line.Length);

            // The line at the top stays there in another width
            Content.Act(Text, ControlAction.ScrollIntoView, row: 10);
            RunFrame();
            TestApp.Window.RequestFrame(new Size(200, WindowSize.Height), 1);
            RunFrame();
            TestApp.Window.RequestFrame(WindowSize, 1);
            RunFrame();
            Input.Click(new Point(5, WindowSize.Height / 2));
            RunFrame();
            PressKey(SDLK_RIGHT);
            PressKey(SDLK_RIGHT);
            Content.Act(Text, ControlAction.Select, row: 10);
            await Assert.That(Copy()).IsEqualTo(line);
        }

        [Test]
        public async Task AnotherTextStartsOverAndKeepsZoomFindAndFocus()
        {
            Show(string.Join('\n', Enumerable.Repeat("word", 100)), jobs: TestApp.App.Jobs);

            for (var i = 0; i < 4; i++)
            {
                PressKey(SDLK_PLUS, SDL_KMOD_LCTRL);
            }

            PressKey(SDLK_F, SDL_KMOD_LCTRL);
            Input.TypeText("word");
            RunFrame();
            Content.Act(Text, ControlAction.Focus);
            PressKey(SDLK_END, SDL_KMOD_LCTRL);
            PressKey(SDLK_UP, SDL_KMOD_LSHIFT);

            Replace(string.Join('\n', Enumerable.Range(0, 100)) + "\nword");
            await Assert.That(Copy()).IsEqualTo("0");

            var zoomedCell = TestApp.App.Fonts.GetCodeCell(new Scale(1).ToFontPixels(16));
            Input.Click(new Point(5, zoomedCell.Height * 3 + zoomedCell.Height / 2));
            RunFrame();
            await Assert.That(Copy()).IsEqualTo("3");

            // Change the text in the same posted action, before the search of the old one can end
            TestApp.Post(() =>
            {
                Content.HandleInput(new InputEvent { Kind = InputKind.KeyPressed, Key = Key.F3 }, Time);
                SetText("a\nb\nword\nword");
            });
            RunFrame();
            TestApp.RunUntil(() => Text.GetRows(offset: 2, limit: 1)[0].IsSelected);
            await Assert.That(Copy()).IsEqualTo("word");
            await Assert.That(TestApp.FindEntry("Find", Role.TextField).Value).IsEqualTo("word");
        }

        [Test]
        public async Task FindButtonDoesNotCoverTheLineNumbers()
        {
            Show("word");
            var button = TestApp.FindEntry("Find", Role.Button);
            await Assert.That(button.IsHidden).IsFalse();
            await Assert.That(button.Bounds.Right).IsEqualTo(WindowSize.Width);

            TestApp.Window.RequestFrame(WindowSize with { Width = 25 }, 1);
            RunFrame();
            await Assert.That(TestApp.FindEntry("Find", Role.Button).IsHidden).IsTrue();
        }

        [Test]
        public async Task TextThatWasHiddenKeepsCaretAndScrollPosition()
        {
            Show(string.Join('\n', Enumerable.Range(0, 100)));
            PressKey(SDLK_END, SDL_KMOD_LCTRL);

            var build = TestApp.App.Windows[0].BuildContent;
            TestApp.App.Windows[0].BuildContent = null;
            Content.SetOutdated();
            RunFrame();
            TestApp.App.Windows[0].BuildContent = build;
            Content.SetOutdated();
            RunFrame();
            Content.Act(Text, ControlAction.Focus);
            await Assert.That(Copy()).IsEqualTo("99");

            Input.Click(GetPoint(0, 0));
            RunFrame();
            await Assert.That(Copy()).IsNotEqualTo("0");
        }

        private void AddLines()
        {
            Document!.Add(new TextBlock(string.Join('\n', Enumerable.Repeat("line", 50)).AsMemory()));
            Content.SetOutdated();
        }

        /// <summary>More lines arrive in the same frame as the last input, and once more after that.</summary>
        [Test]
        [Arguments("nothing", true)]
        [Arguments("Ctrl+Up", false)]
        [Arguments("touchpad", false)]
        [Arguments("wheel back", true)]
        [Arguments("Ctrl+End", true)]
        [Arguments("Page Down", true)]
        [Arguments("held thumb", true)]
        [Arguments("select", false)]
        [Arguments("open block", false)]
        public async Task NewLinesScrollOnlyFromTheEnd(string step, bool follows)
        {
            // The first row is cut, so whole rows end before the end of the text
            TestApp.Window.RequestFrame(new Size(400, Cell.Height * 12 + Cell.Height / 3), 1);
            Show($"{string.Join('\n', Enumerable.Range(0, 50))}\n{{\n{new string('\n', 50)}}}", SyntaxLanguage.KeyValues, followsEnd: true);
            var scrollbar = ((TextPanel)Text.Control).Vertical;
            Input.MoveTo(new Point(100, 50));

            switch (step)
            {
                case "Ctrl+Up":
                    Input.Type(SDLK_UP, SDL_KMOD_LCTRL);
                    break;

                case "touchpad":
                    Input.TurnWheel(0.1f);
                    break;

                case "wheel back":
                    Input.TurnWheel(1);
                    RunFrame();
                    Input.TurnWheel(-1);
                    break;

                case "Ctrl+End":
                    Input.TurnWheel(1);
                    RunFrame();
                    Input.Type(SDLK_END, SDL_KMOD_LCTRL);
                    break;

                case "Page Down":
                    Input.TurnWheel(1);
                    RunFrame();
                    Input.Type(SDLK_PAGEDOWN);
                    break;

                case "held thumb":
                    Input.TurnWheel(100);
                    RunFrame();
                    Input.MoveTo(scrollbar.Place.Location + new Size(5, 10));
                    Input.Press();
                    Input.MoveTo(new Point(200, 1000));
                    RunFrame();
                    AddLines();
                    RunFrame();
                    Input.Release();
                    break;

                case "select":
                    Input.Type(SDLK_UP, SDL_KMOD_LSHIFT);
                    break;

                case "open block":
                    Content.Act(Text, ControlAction.Collapse, row: 50);
                    RunFrame();
                    Content.Act(Text, ControlAction.Expand, row: 50);
                    break;
            }

            AddLines();
            RunFrame();
            var offset = scrollbar.Offset;
            AddLines();
            RunFrame();

            await Assert.That(scrollbar.Offset).IsEqualTo(follows ? scrollbar.Range : offset);
        }
    }
}
