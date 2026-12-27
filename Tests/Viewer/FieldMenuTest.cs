using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using SDL;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;
using static SDL.SDL_Keycode;
using static SDL.SDL_Keymod;

namespace Tests.Viewer
{
    /// <summary>Tests of the context menu of a text field.</summary>
    public sealed class FieldMenuTest : IDisposable
    {
        private const string AllItems = "Cut Copy Paste Delete Select all";

        private readonly TestPlatform Platform = new() { ClipboardText = "pasted" };
        private readonly TestApp TestApp;
        private readonly List<string> Results = [];
        private string First = "one two";
        private string Last = "last";
        private string Second = "second";
        private bool IsFirstDisabled;

        private TestInput Input => TestApp.Input;

        private UiWindow Content => TestApp.App.Windows[0].Content;

        private IEnumerable<ControlEntry> OpenItems => Content.Describe().Where(static entry => entry.Control is { IsInPopup: true, Role: Role.MenuItem });

        /// <summary>Names of the items in the open menu that are not gray.</summary>
        private string EnabledItems => string.Join(' ', OpenItems.Where(static entry => entry.IsEnabled).Select(static entry => entry.Name));

        public FieldMenuTest()
        {
            TestApp = new TestApp(Platform, new Size(400, 300));
            TestApp.App.Windows[0].BuildContent = Build;
            TestApp.RunFrame();
        }

        public void Dispose() => TestApp.Dispose();

        private void SetFirst(string text) => First = text;

        private void DisableFirst()
        {
            IsFirstDisabled = true;
            Content.SetOutdated();
            TestApp.RunFrame();
        }

        private void Build(Ui ui)
        {
            using (ui.Column())
            {
                using (ui.Row("Name:"))
                using (ui.Disable(IsFirstDisabled))
                {
                    if (ui.TextField("", ref First))
                    {
                        Results.Add(First);
                    }
                }

                ui.TextField("Second", ref Second);

                using (ui.Area())
                {
                    ui.Label("Free space");
                }

                ui.TextField("Last", ref Last);
            }
        }

        private Control Find(string name) => Content.Describe().Single(entry => entry.Name == name && entry.Role is not (Role.Menu or Role.Label)).Control;

        private string GetFocused() => Content.Describe().Find(static entry => entry.IsFocused)?.Name ?? "None";

        private void Click(Point point, SDLButton button)
        {
            Input.MoveTo(point);
            Input.Press(button);
            Input.Release(button);
            TestApp.RunFrame();
        }

        private void Choose(string item)
        {
            Input.Click(Find(item));
            TestApp.RunFrame();
            TestApp.RunFrame();
        }

        private void Type(SDL_Keycode key, SDL_Keymod modifiers = SDL_KMOD_NONE)
        {
            Input.Type(key, modifiers);
            TestApp.RunFrame();
        }

        /// <summary>Clicks with the right button, some pixels behind the start of the text.</summary>
        private void RightClick(string name, int distance = 1)
        {
            var place = Find(name).Place;
            Click(new Point(place.X + 8 + distance, place.Y + place.Height / 2), SDLButton.SDL_BUTTON_RIGHT);
        }

        /// <summary>Focuses the first field with the mouse, and selects "one".</summary>
        private void SelectFirstWord()
        {
            Input.Click(Find("Name"));
            Input.Type(SDLK_HOME);
            Input.Type(SDLK_RIGHT, SDL_KMOD_LCTRL | SDL_KMOD_LSHIFT);
            Input.Type(SDLK_LEFT, SDL_KMOD_LSHIFT);
            TestApp.RunFrame();
        }

        [Test]
        public async Task RightClickFocusesPlacesTheCaretAndOpensTheMenu()
        {
            Input.Click(Find("Second"));
            RightClick("Name");
            var items = string.Join(' ', OpenItems.Select(static entry => entry.Name));
            var menu = Content.Describe().Single(static entry => entry.Role == Role.Menu);
            Type(SDLK_ESCAPE);
            Input.TypeText("x");
            TestApp.RunFrame();

            await Assert.That(items).IsEqualTo(AllItems);
            await Assert.That(menu.Name).IsEqualTo("Name");
            await Assert.That(GetFocused()).IsEqualTo("Name");
            await Assert.That(First).IsEqualTo("xone two");
        }

        [Test]
        public async Task ItemsWithNothingToActOnAreGray()
        {
            RightClick("Name");
            var withoutSelection = EnabledItems;
            Type(SDLK_ESCAPE);

            SelectFirstWord();
            RightClick("Name");
            var withSelection = EnabledItems;
            Type(SDLK_ESCAPE);

            Type(SDLK_A, SDL_KMOD_LCTRL);
            Platform.ClipboardText = null;
            RightClick("Name");

            await Assert.That(withoutSelection).IsEqualTo("Paste Select all");
            await Assert.That(withSelection).IsEqualTo(AllItems);
            await Assert.That(EnabledItems).IsEqualTo("Cut Copy Delete");
        }

        [Test]
        [Arguments("Cut", SDLK_T, " two", "one")]
        [Arguments("Copy", SDLK_C, "one two", "one")]
        [Arguments("Paste", SDLK_P, "pasted two", null)]
        [Arguments("Delete", SDLK_D, " two", null)]
        public async Task ItemActsOnTheSelectionOnce(string item, SDL_Keycode letter, string expected, string? copied)
        {
            foreach (var byKey in new[] { false, true })
            {
                SetFirst("one two");
                Results.Clear();
                SelectFirstWord();
                RightClick("Name");

                if (byKey)
                {
                    Type(letter);
                }
                else
                {
                    Choose(item);
                }

                TestApp.RunFrame();

                await Assert.That(First).IsEqualTo(expected);
                await Assert.That(Platform.CopiedText).IsEqualTo(copied);
                await Assert.That(string.Join('|', Results)).IsEqualTo(expected == "one two" ? "" : expected);
                await Assert.That(GetFocused()).IsEqualTo("Name");
                await Assert.That(Platform.CaretPlace).IsNotNull();
            }
        }

        [Test]
        public async Task SelectAllSelectsAndUndoTakesACutBack()
        {
            RightClick("Name");
            Choose("Select all");
            RightClick("Name", distance: 5);
            Choose("Cut");
            var cut = First;
            Type(SDLK_Z, SDL_KMOD_LCTRL);

            await Assert.That(cut).IsEmpty();
            await Assert.That(Platform.CopiedText).IsEqualTo("one two");
            await Assert.That(First).IsEqualTo("one two");
        }

        [Test]
        public async Task RightClickBesideTheSelectionEndsIt()
        {
            SelectFirstWord();
            RightClick("Name", distance: 200);

            await Assert.That(EnabledItems).IsEqualTo("Paste Select all");
        }

        [Test]
        public async Task DragWithTheRightButtonSelectsNothing()
        {
            var place = Find("Name").Place;
            Input.MoveTo(new Point(place.X + 9, place.Y + 10));
            Input.Press(SDLButton.SDL_BUTTON_RIGHT);
            Input.MoveTo(new Point(place.X + 60, place.Y + 10));
            Input.Release(SDLButton.SDL_BUTTON_RIGHT);
            TestApp.RunFrame();

            await Assert.That(EnabledItems).IsEqualTo("Paste Select all");
        }

        [Test]
        [Arguments(SDLK_APPLICATION, SDL_KMOD_NONE)]
        [Arguments(SDLK_F10, SDL_KMOD_LSHIFT)]
        public async Task KeyOpensTheMenuAtTheCaret(SDL_Keycode key, SDL_Keymod modifiers)
        {
            Input.Click(Find("Name"));
            Input.Type(SDLK_END);
            TestApp.RunFrame();
            var caret = Platform.CaretPlace!.Value;
            Type(key, modifiers);
            var menu = Content.Describe().Single(static entry => entry.Role == Role.Menu).Bounds;

            await Assert.That(menu.Location).IsEqualTo(new Point(caret.Left, caret.Bottom));
            await Assert.That(Find("Cut").IsChosenItem).IsTrue();
        }

        private Rectangle GetMenuPlace() => Content.Describe().Single(static entry => entry.Role == Role.Menu).Bounds;

        [Test]
        public async Task MenuNearTheLowerEdgeOpensUpwards()
        {
            RightClick("Last");
            var place = Find("Last").Place;
            var byMouse = GetMenuPlace();
            Type(SDLK_ESCAPE);

            var caret = Platform.CaretPlace!.Value;
            Type(SDLK_APPLICATION);
            var byKey = GetMenuPlace();

            await Assert.That(byMouse.Bottom).IsEqualTo(place.Y + place.Height / 2);
            await Assert.That(byKey.Bottom).IsEqualTo(caret.Top);
            await Assert.That(byKey.Left).IsEqualTo(caret.Left);
        }

        [Test]
        public async Task MenuOfAFieldOutsideOfTheWindowOpensInside()
        {
            Input.Click(Find("Last"));
            TestApp.RunFrame();
            Type(SDLK_APPLICATION);

            // The field is cut off below then, and the menu stays open
            TestApp.Window.RequestFrame(new Size(300, 200), 1);
            TestApp.RunFrame();
            var smaller = GetMenuPlace();
            Type(SDLK_ESCAPE);

            await Assert.That(new Rectangle(0, 0, 300, 200).Contains(smaller)).IsTrue();
        }

        [Test]
        [Arguments(SDLK_C, "one two")]
        [Arguments(SDLK_T, " two")]
        [Arguments(SDLK_D, " two")]
        public async Task HeldLetterIsNotTypedIntoTheField(SDL_Keycode letter, string expected)
        {
            SelectFirstWord();
            RightClick("Name");
            Input.PressKey(letter);

            for (var i = 0; i < 3; i++)
            {
                TestApp.RunFrame();
                Input.PressKey(letter, isRepeat: true);
                Input.SendText("x");
            }

            Input.ReleaseKey(letter);
            TestApp.RunFrame();
            var held = First;
            Input.Type(SDLK_END);
            Input.TypeText("x");
            TestApp.RunFrame();

            await Assert.That(held).IsEqualTo(expected);
            await Assert.That(First).IsEqualTo(expected + "x");
        }

        [Test]
        [Arguments(SDLK_F10)]
        [Arguments(SDLK_LALT)]
        [Arguments(SDLK_TAB)]
        public async Task BarKeysAndTabCloseTheMenuAndGiveTheFocusBack(SDL_Keycode key)
        {
            RightClick("Name");
            Type(key);

            await Assert.That(OpenItems).IsEmpty();
            await Assert.That(GetFocused()).IsEqualTo("Name");
            await Assert.That(Platform.CaretPlace).IsNotNull();
        }

        [Test]
        public async Task MenuIsGoneWithTheFrameThatDisablesTheField()
        {
            RightClick("Name");
            var place = GetMenuPlace();
            var edges = new Vector4(place.Left, place.Top, place.Right, place.Bottom);
            var wasPainted = Content.DrawList.Rects.ToArray().Any(rect => rect.Place == edges);

            DisableFirst();

            await Assert.That(wasPainted).IsTrue();
            await Assert.That(OpenItems).IsEmpty();
            await Assert.That(Content.DrawList.Rects.ToArray().Any(rect => rect.Place == edges)).IsFalse();
        }

        [Test]
        public void RepeatedFrameWithAPartialSelectionAllocatesNothing()
        {
            SelectFirstWord();
            RightClick("Name");

            RepeatedFrame.AllocatesNothing(() =>
            {
                Content.Build(new Size(400, 300), 1, TimeSpan.Zero);
                Content.Build(new Size(300, 300), 1, TimeSpan.Zero);
            });
        }

        [Test]
        public async Task PasteStaysInItsFieldWhenTheFocusMoves()
        {
            RightClick("Name");
            Input.Click(Find("Paste"));

            // The platform sends the text only after the frame. Click beside the place of the menu.
            var second = Find("Second").Place;
            Input.MoveTo(new Point(second.Right - 5, second.Y + 5));
            Input.Press();
            Input.Release();
            Input.TypeText("x");
            TestApp.RunFrame();
            TestApp.RunFrame();

            await Assert.That(First).IsEqualTo("pastedone two");
            await Assert.That(Second).Contains("x");
            await Assert.That(Second).DoesNotContain("pasted");
        }

        [Test]
        public async Task RightClickOnAnotherFieldOpensThatMenu()
        {
            RightClick("Name");

            // Beside the open menu
            var second = Find("Second").Place;
            Click(new Point(second.Right - 5, second.Y + 5), SDLButton.SDL_BUTTON_RIGHT);

            await Assert.That(Content.Describe().Single(static entry => entry.Role == Role.Menu).Name).IsEqualTo("Second");
            await Assert.That(GetFocused()).IsEqualTo("Second");
        }

        [Test]
        public async Task RowsWithoutIconsAreAsHighAsThoseWithIcons()
        {
            RightClick("Name");

            var heights = OpenItems.Select(static entry => entry.Bounds.Height).Distinct();
            await Assert.That(heights.Single()).IsEqualTo(Theme.IconSize + Theme.SmallSpacing * 2);
            await Assert.That(OpenItems.All(static entry => entry.Shortcut == null)).IsTrue();
        }
    }
}
