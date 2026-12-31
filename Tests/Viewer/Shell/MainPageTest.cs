using System.Drawing;
using System.Threading.Tasks;
using SDL;
using ValveResourceFormat.UI.Controls;

namespace Tests.Viewer
{
    /// <summary>Tests of Tab through the main window, and of the allocations of a repeated frame.</summary>
    public sealed class MainPageTest : IDisposable
    {
        private readonly TestApp TestApp = new(new TestPlatform(), new Size(765, 464));

        public MainPageTest() => TestApp.ShowMainPage();

        public void Dispose() => TestApp.Dispose();

        [Test]
        public async Task TabGoesFromTheMenuBarToTheTabsAndIntoTheContent()
        {
            TestApp.OpenTab("First", static ui => ui.Button("Page"));
            TestApp.Input.Click(TestApp.Find("System menu"));

            var focused = new List<string?>();

            for (var i = 0; i < 6; i++)
            {
                TestApp.Type(SDL_Keycode.SDLK_TAB);
                focused.Add(TestApp.FocusedName);
            }

            TestApp.Input.Click(TestApp.Find("Page"));
            TestApp.Click("System menu");
            focused.Add(TestApp.FocusedName);

            await Assert.That(string.Join(' ', focused)).IsEqualTo("Version Menu bar Discord Tabs Explorer Page Page");
        }

        [Test]
        public void RepeatedFrameAllocatesNothing()
        {
            var content = TestApp.Content;
            var wide = new Size(765, 464);
            var narrow = new Size(390, 464);

            RepeatedFrame.AllocatesNothing(() =>
            {
                content.Build(wide, 1, TimeSpan.Zero);
                TestApp.Window.OnPresented(wide, content.DrawList.TitleBar);
                content.Build(narrow, 1, TimeSpan.Zero);
                TestApp.Window.OnPresented(narrow, content.DrawList.TitleBar);
            });
        }
    }
}
