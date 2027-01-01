using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using SDL;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;
using static SDL.SDL_Keycode;

namespace Tests.Viewer
{
    /// <summary>Tests of the context menu of a tab, and of the menu bar in the main window.</summary>
    public sealed class TabMenuTest : IDisposable
    {
        private readonly TestApp TestApp = new(new TestPlatform(), new Size(870, 600));

        private TabList Tabs => TestApp.App.ActiveTabs;

        private UiWindow Content => TestApp.Content;

        /// <summary>Names of the items in the open menu.</summary>
        private string OpenItems => string.Join(", ", Content.Describe().Where(static entry => entry.Control is { IsInPopup: true, Role: Role.MenuItem }).Select(static entry => entry.Name));

        public TabMenuTest() => TestApp.ShowMainPage();

        public void Dispose() => TestApp.Dispose();

        private Rectangle GetMenuPlace() => Content.Describe().Single(static entry => entry.Role == Role.Menu).Bounds;

        [Test]
        [Arguments(SDLK_T, "e", "b", "a [b] c d")]
        [Arguments(SDLK_T, "b", "b", "a [c] d e")]
        [Arguments(SDLK_T, "e", "e", "a b c [d]")]
        [Arguments(SDLK_O, "b", "b", "[b]")]
        [Arguments(SDLK_O, "b", "d", "[b]")]
        [Arguments(SDLK_O, "d", "b", "[d]")]
        [Arguments(SDLK_A, "b", "d", "")]
        [Arguments(SDLK_R, "b", "a", "[a] b")]
        [Arguments(SDLK_R, "b", "b", "a [b]")]
        [Arguments(SDLK_R, "b", "d", "a [b]")]
        [Arguments(SDLK_L, "d", "e", "d [e]")]
        [Arguments(SDLK_L, "d", "d", "[d] e")]
        [Arguments(SDLK_L, "d", "a", "[d] e")]
        public async Task CommandClosesAndSelects(SDL_Keycode letter, string tab, string selected, string expected)
        {
            TestApp.OpenTabs(5);
            TestApp.Run(() => Tabs.Select(Tabs.Tabs.Single(tab => tab.Title == selected)));
            TestApp.Click(tab, SDLButton.SDL_BUTTON_RIGHT);
            TestApp.Type(letter);

            var focused = expected.Length > 0 ? "Button" : "Text";
            await Assert.That(TestApp.Titles).IsEqualTo(expected);
            await Assert.That(OpenItems).IsEmpty();
            await Assert.That(TestApp.FocusedName).IsEqualTo(focused);
        }

        [Test]
        public async Task MenuKeepsItsTabWhileOthersOpenAndClose()
        {
            TestApp.OpenTabs(3);
            TestApp.Click("b", SDLButton.SDL_BUTTON_RIGHT);
            var items = OpenItems;
            var place = GetMenuPlace();

            // The new tab goes before b, and a and c close
            TestApp.Run(() => Tabs.Select(TestApp.OpenedTabs[0]));
            TestApp.OpenTab("new");
            TestApp.Run(() => Tabs.Close(Tabs.Tabs.Single(static tab => tab.Title == "a")));
            TestApp.Run(() => Tabs.Close(Tabs.Tabs.Single(static tab => tab.Title == "c")));

            await Assert.That(TestApp.Titles).IsEqualTo("[new] b");
            await Assert.That(OpenItems).IsEqualTo(items);
            await Assert.That(GetMenuPlace()).IsEqualTo(place);

            TestApp.Click("Close tab");
            await Assert.That(TestApp.Titles).IsEqualTo("[new]");
        }

        [Test]
        public async Task MenuClosesWithItsTab()
        {
            TestApp.OpenTabs(3);
            TestApp.Click("b", SDLButton.SDL_BUTTON_RIGHT);
            var items = OpenItems;
            TestApp.Run(() => Tabs.Close(TestApp.OpenedTabs[1]));
            TestApp.RunFrame();

            await Assert.That(items).IsNotEmpty();
            await Assert.That(OpenItems).IsEmpty();
        }

        [Test]
        public async Task NothingClosesTheConsole()
        {
            TestApp.OpenTabs(2);
            TestApp.Click("Console", SDLButton.SDL_BUTTON_RIGHT);
            var items = OpenItems;
            TestApp.Type(SDLK_ESCAPE);

            TestApp.Click("Console");
            TestApp.Click("Console", SDLButton.SDL_BUTTON_MIDDLE);
            TestApp.Type(SDLK_W, SDL_Keymod.SDL_KMOD_LCTRL);
            var canAct = TestApp.Content.Act(TestApp.FindEntry("Console", Role.Tab), ControlAction.Close);
            TestApp.Run(() => Tabs.Close(Tabs.Tabs[0]));

            await Assert.That(items).IsEqualTo("Close all tabs, Close all tabs to right, Clear console");
            await Assert.That(canAct).IsFalse();
            await Assert.That(Tabs.Tabs[0]).IsSameReferenceAs(TestApp.App.ActiveTab);
            await Assert.That(Tabs.Selected.Title).IsEqualTo("Console");
            await Assert.That(TestApp.Titles).IsEqualTo("a b");
        }

        [Test]
        [Arguments(SDLK_F10)]
        [Arguments(SDLK_LALT)]
        public async Task GoingToTheBarLeavesTheFocusOfALoadingTabPending(SDL_Keycode key)
        {
            var loaded = new TaskCompletionSource();
            var tab = TestApp.CreateTab("slow", async (tab, _) =>
            {
                await loaded.Task;
                return new TestView(tab, static ui => ui.Button("Button"));
            });
            TestApp.Run(() => Tabs.Add(tab));
            TestApp.Run(() => tab.Load());

            TestApp.Type(key);
            var duringBar = TestApp.FocusedName;
            TestApp.Type(key);
            loaded.SetResult();
            TestApp.Load(tab);

            await Assert.That(duringBar).IsEqualTo("Menu bar");
            await Assert.That(TestApp.FocusedName).IsEqualTo("Button");
        }
    }
}
