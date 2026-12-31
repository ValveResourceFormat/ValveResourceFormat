using System.Drawing;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using SDL;
using ValveResourceFormat.App.Configuration;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;
using static SDL.SDL_Keycode;

namespace Tests.Viewer
{
    /// <summary>Tests from the event of SDL to the choice that the view gets from a dropdown.</summary>
    [NotInParallel(nameof(Automation))]
    public sealed class DropdownTest : IDisposable
    {
        private static readonly string[] Items = ["Low", "Medium", "High", "Very High", "Highest"];

        private readonly TestApp TestApp = new(new TestPlatform(), new Size(400, 300));

        /// <summary>Choices that the view got, in order.</summary>
        private readonly List<int> Results = [];

        private int Selected = 2;

        private TestInput Input => TestApp.Input;

        private UiWindow Content => TestApp.Content;

        private bool IsOpen => Content.Describe().Exists(static entry => entry.Role == Role.ListBox);

        /// <summary>Highlighted item of the open list.</summary>
        private string Highlighted => FindList().Value!;

        public DropdownTest()
        {
            TestApp.App.Windows[0].BuildContent = Build;
            TestApp.RunFrame();
        }

        public void Dispose() => TestApp.Dispose();

        private void Build(Ui ui)
        {
            using (ui.Scroll("Page"))
            {
                if (ui.Dropdown("Quality", ref Selected, Items))
                {
                    Results.Add(Selected);
                }

                ui.Button("Button");
                ui.Add<TestBox>(Role.Icon, "Below", nameof(DropdownTest), 1).SetSize(50, 1000);
            }
        }

        private ControlEntry FindBox() => Content.Describe().Single(static entry => entry.Role == Role.Dropdown);

        private ControlEntry FindList() => Content.Describe().Single(static entry => entry.Role == Role.ListBox);

        [Test]
        [Arguments(true)]
        [Arguments(false)]
        public async Task MouseChoosesByTwoClicksOrByADrag(bool isDrag)
        {
            Input.MoveTo(FindBox().Control);
            Input.Press();

            if (!isDrag)
            {
                Input.Release();
            }

            TestApp.RunFrame();
            var item = FindList().GetRows(0, Items.Length).Single(static row => row.Text == "Very High").Bounds!.Value;
            Input.MoveTo(item.Location + item.Size / 2);
            TestApp.RunFrame();
            var highlighted = Highlighted;
            var value = FindBox().Value;

            if (!isDrag)
            {
                Input.Press();
            }

            Input.Release();
            TestApp.RunFrame();

            await Assert.That(highlighted).IsEqualTo("Very High");
            await Assert.That(value).IsEqualTo("High");
            await Assert.That(string.Join(' ', Results)).IsEqualTo("3");
            await Assert.That(IsOpen).IsFalse();
            await Assert.That(FindBox().IsFocused).IsTrue();
        }

        [Test]
        public async Task KeysOpenHighlightAndChooseInOneFrame()
        {
            Input.PressKey(SDLK_TAB);
            Input.PressKey(SDLK_SPACE);

            // The system also sends the text of the key
            Input.SendText(" ");
            Input.ReleaseKey(SDLK_SPACE);
            Input.Type(SDLK_HOME);
            Input.Type(SDLK_UP);
            Input.Type(SDLK_DOWN);
            Input.Type(SDLK_SPACE);
            TestApp.RunFrame();

            await Assert.That(string.Join(' ', Results)).IsEqualTo("1");
            await Assert.That(IsOpen).IsFalse();
        }

        [Test]
        [Arguments(SDLK_ESCAPE, "", "Quality")]
        [Arguments(SDLK_TAB, "0", "Button")]
        public async Task KeyClosesTheListWithOrWithoutAChoice(SDL_Keycode key, string expectedResults, string expectedFocus)
        {
            Input.Click(FindBox().Control);
            Input.Type(SDLK_HOME);
            Input.Type(key);
            TestApp.RunFrame();

            await Assert.That(string.Join(' ', Results)).IsEqualTo(expectedResults);
            await Assert.That(IsOpen).IsFalse();
            await Assert.That(Content.Describe().Single(static entry => entry.IsFocused).Name).IsEqualTo(expectedFocus);
        }

        [Test]
        public async Task LettersOfAClosedListDoNotCount()
        {
            Input.PressKey(SDLK_TAB);
            Input.TypeText("very");
            Input.Type(SDLK_ESCAPE);
            Input.TypeText("m");
            TestApp.RunFrame();

            await Assert.That(Highlighted).IsEqualTo("Medium");
        }

        [Test]
        public async Task ItemsOfARemovedDropdownAreFreed()
        {
            var items = ShowAndRemove();
            TestApp.RunFrames();
            GC.Collect();
            await Assert.That(items.IsAlive).IsFalse();

            [MethodImpl(MethodImplOptions.NoInlining)]
            WeakReference ShowAndRemove()
            {
                string[] items = ["a", "b"];
                TestApp.App.Windows[0].BuildContent = ui => ui.Dropdown("Short", ref Selected, items);
                TestApp.RunFrame();
                TestApp.App.Windows[0].BuildContent = static ui => ui.Button("Button");
                return new WeakReference(items);
            }
        }

        [Test]
        [Arguments(SDLK_HOME, "Low")]
        [Arguments(SDLK_UP, "Low")]
        [Arguments(SDLK_DOWN, "Highest")]
        [Arguments(SDLK_END, "Highest")]
        [Arguments(SDLK_H, "Highest")]
        public async Task KeysSkipHeaders(SDL_Keycode key, string expected)
        {
            string[] items = ["Header", "Low", "High header", "Middle", "High header", "Highest", "Header"];
            var selected = 3;
            TestApp.App.Windows[0].BuildContent = ui => ui.Dropdown("Quality", ref selected, items, new HashSet<int> { 0, 2, 4, 6 });
            Content.SetOutdated();
            TestApp.RunFrame();
            Input.Click(FindBox().Control);

            if (key == SDLK_H)
            {
                Input.TypeText("h");
            }
            else
            {
                Input.Type(key);
            }

            TestApp.RunFrame();

            await Assert.That(Highlighted).IsEqualTo(expected);
        }

        [Test]
        public async Task KeysOfTheDropdownPressNoShortcut()
        {
            var pressed = new List<Key>();
            TestApp.App.Windows[0].BuildContent = ui =>
            {
                Build(ui);

                foreach (var key in new[] { Key.V, Key.H, Key.Up, Key.Left, Key.F5 })
                {
                    if (ui.Shortcut(new(key)))
                    {
                        pressed.Add(key);
                    }
                }
            };

            // The first letter opens the list
            Input.PressKey(SDLK_TAB);
            Input.TypeText("very h");
            Input.Type(SDLK_LEFT);
            Input.Type(SDLK_UP);
            TestApp.RunFrame();
            var highlighted = Highlighted;
            var before = pressed.Count;
            Input.Type(SDLK_F5);
            TestApp.RunFrame();

            await Assert.That(highlighted).IsEqualTo("High");
            await Assert.That(before).IsEqualTo(0);
            await Assert.That(string.Join(' ', pressed)).IsEqualTo("F5");
            await Assert.That(IsOpen).IsFalse();
        }

        [Test]
        public async Task ClosedDropdownChangesNeitherByTheWheelNorByKeys()
        {
            Input.PressKey(SDLK_TAB);
            Input.Type(SDLK_UP);

            // The page scrolls back to the focused box in the frame of a key
            TestApp.RunFrame();
            Input.MoveTo(FindBox().Control);
            Input.TurnWheel(-1);
            TestApp.RunFrame();

            await Assert.That(Results).IsEmpty();
            await Assert.That(IsOpen).IsFalse();
            await Assert.That(Content.Describe().Single(static entry => entry.Name == "Page").ScrollPosition).IsGreaterThan(0);
        }
    }
}
