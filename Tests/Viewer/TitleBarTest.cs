using System.Drawing;
using System.Linq;
using System.Runtime.Versioning;
using System.Threading.Tasks;
using SDL;
using TUnit.Core.Enums;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.App.Platform;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;
using Windows.Win32;

namespace Tests.Viewer
{
    public class TitleBarTest
    {
        [Test]
        [RunOn(OS.Windows)]
        [SupportedOSPlatform("windows10.0.19041")]
        [Arguments(0, 0, false, PInvoke.HTTOPLEFT)]
        [Arguments(4, 4, false, PInvoke.HTTOPLEFT)]
        [Arguments(5, 4, false, PInvoke.HTTOP)]
        [Arguments(1267, 0, false, PInvoke.HTTOP)]
        [Arguments(1268, 0, false, PInvoke.HTTOPRIGHT)]
        [Arguments(1271, 4, false, PInvoke.HTTOPRIGHT)]
        [Arguments(600, 4, false, PInvoke.HTTOP)]
        [Arguments(600, 5, false, PInvoke.HTCAPTION)]
        [Arguments(4, 5, false, PInvoke.HTLEFT)]
        [Arguments(-1, 20, false, PInvoke.HTLEFT)]
        [Arguments(8, 5, false, PInvoke.HTLEFT)]
        [Arguments(9, 5, false, PInvoke.HTCAPTION)]
        [Arguments(8, 64, false, PInvoke.HTLEFT)]
        [Arguments(3, 20, false, PInvoke.HTLEFT)]
        [Arguments(6, 6, false, null)]
        [Arguments(63, 63, false, null)]
        [Arguments(5, 6, false, PInvoke.HTLEFT)]
        [Arguments(64, 20, false, PInvoke.HTCAPTION)]
        [Arguments(20, 64, false, PInvoke.HTCAPTION)]
        [Arguments(71, 4, false, PInvoke.HTTOP)]
        [Arguments(71, 5, false, null)]
        [Arguments(71, 34, false, null)]
        [Arguments(71, 35, false, PInvoke.HTCAPTION)]
        [Arguments(71, 0, true, null)]
        [Arguments(1263, 20, false, PInvoke.HTCLOSE)]
        [Arguments(1264, 20, false, PInvoke.HTRIGHT)]
        [Arguments(1271, 69, false, PInvoke.HTRIGHT)]
        [Arguments(1200, 20, false, PInvoke.HTMAXBUTTON)]
        [Arguments(1150, 20, false, PInvoke.HTMINBUTTON)]
        [Arguments(1136, 34, false, PInvoke.HTOBJECT)]
        [Arguments(1092, 5, false, PInvoke.HTOBJECT)]
        [Arguments(1092, 4, false, PInvoke.HTTOP)]
        [Arguments(1091, 20, false, PInvoke.HTCAPTION)]
        [Arguments(1250, 34, false, PInvoke.HTCLOSE)]
        [Arguments(1250, 35, false, PInvoke.HTCAPTION)]
        [Arguments(600, 69, false, PInvoke.HTCAPTION)]
        [Arguments(600, 70, false, null)]
        [Arguments(0, 70, false, null)]
        [Arguments(0, 0, true, PInvoke.HTCAPTION)]
        [Arguments(600, 0, true, PInvoke.HTCAPTION)]
        [Arguments(0, 20, true, PInvoke.HTCAPTION)]
        [Arguments(6, 20, true, null)]
        [Arguments(1110, 0, true, PInvoke.HTOBJECT)]
        [Arguments(1150, 0, true, PInvoke.HTMINBUTTON)]
        [Arguments(1200, 0, true, PInvoke.HTMAXBUTTON)]
        [Arguments(1271, 0, true, PInvoke.HTCLOSE)]
        [Arguments(1271, 34, true, PInvoke.HTCLOSE)]
        [Arguments(600, 70, true, null)]
        public Task WindowsIsToldWhatIsUnderThePointer(int x, int y, bool isMaximized, uint? expected)
            => CheckHit(new Point(x, y), isMaximized, 96, expected);

        // At 144 DPI, the frame is 5 and the padding 6 pixels wide
        [Test]
        [RunOn(OS.Windows)]
        [SupportedOSPlatform("windows10.0.19041")]
        [Arguments(5, 6, PInvoke.HTTOPLEFT)]
        [Arguments(106, 6, PInvoke.HTTOP)]
        [Arguments(106, 7, null)]
        [Arguments(106, 51, null)]
        [Arguments(106, 52, PInvoke.HTCAPTION)]
        [Arguments(6, 6, PInvoke.HTTOP)]
        [Arguments(1266, 0, PInvoke.HTTOP)]
        [Arguments(1267, 0, PInvoke.HTTOPRIGHT)]
        [Arguments(800, 7, PInvoke.HTCAPTION)]
        [Arguments(11, 8, PInvoke.HTLEFT)]
        [Arguments(12, 8, PInvoke.HTCAPTION)]
        [Arguments(5, 20, PInvoke.HTLEFT)]
        [Arguments(9, 9, null)]
        [Arguments(95, 95, null)]
        [Arguments(96, 20, PInvoke.HTCAPTION)]
        [Arguments(1004, 20, PInvoke.HTOBJECT)]
        [Arguments(1003, 20, PInvoke.HTCAPTION)]
        [Arguments(1260, 20, PInvoke.HTCLOSE)]
        [Arguments(1261, 20, PInvoke.HTRIGHT)]
        [Arguments(1260, 52, PInvoke.HTCAPTION)]
        [Arguments(600, 104, PInvoke.HTCAPTION)]
        [Arguments(600, 105, null)]
        public Task EdgesGrowWithTheScale(int x, int y, uint? expected)
            => CheckHit(new Point(x, y), isMaximized: false, 144, expected);

        [SupportedOSPlatform("windows10.0.19041")]
        private static async Task CheckHit(Point point, bool isMaximized, uint dpi, uint? expected)
        {
            const int Width = 1272;

            using var app = new TestApp(new TestPlatform(), Size.Empty);
            app.Window.RequestFrame(new Size(Width, 796), dpi / 96f);
            app.ShowMainPage();

            var hit = MainWindowProcedure.HitTest(app.App.Windows[0].Content.DrawList.TitleBar, point, Width, isMaximized, dpi);

            await Assert.That(hit).IsEqualTo(expected);
        }

        [Test]
        [RunOn(OS.Windows)]
        [SupportedOSPlatform("windows10.0.19041")]
        [Arguments(96u)]
        [Arguments(144u)]
        public async Task OpenMenuCountsAsContent(uint dpi)
        {
            using var app = new TestApp(new TestPlatform(), Size.Empty);
            app.Window.RequestFrame(new Size(1272, 796), dpi / 96f);
            app.ShowMainPage();
            var content = app.App.Windows[0].Content;

            app.Input.Click(content.Describe().Single(static entry => entry.Name == "File").Control);
            app.RunFrame();
            var menu = content.Describe().Single(static entry => entry.Role == Role.Menu).Bounds;
            var inMenu = (HitTest(menu.Left, menu.Top), HitTest(menu.Right - 1, menu.Bottom - 1));
            var besideMenu = HitTest(menu.Right, menu.Top);

            app.Input.Type(SDL_Keycode.SDLK_ESCAPE);
            app.RunFrame();
            var afterwards = HitTest(menu.Left, menu.Top);

            await Assert.That(inMenu).IsEqualTo((null, null));
            await Assert.That(besideMenu).IsEqualTo(PInvoke.HTCAPTION);
            await Assert.That(afterwards).IsEqualTo(PInvoke.HTCAPTION);

            uint? HitTest(int x, int y) => MainWindowProcedure.HitTest(app.Window.TitleBar, new Point(x, y), 1272, isMaximized: false, dpi);
        }

        [Test]
        [RunOn(OS.Windows)]
        [SupportedOSPlatform("windows10.0.19041")]
        public async Task FreePartOfTheTabBarMovesTheWindow()
        {
            using var app = new TestApp(new TestPlatform(), new Size(870, 600));
            app.ShowMainPage();
            var withoutTabs = HitTest(100);

            app.OpenTab("a");
            app.OpenTab("b");
            var tabs = string.Join(' ', HitTest(72), HitTest(271), HitTest(273), HitTest(474), HitTest(475), HitTest(800));

            // The arrow buttons take the last 48
            for (var i = 0; i < 40; i++)
            {
                app.OpenTab("more");
            }

            var arrows = string.Join(' ', HitTest(100), HitTest(870 - 48), HitTest(870 - 34), HitTest(870 - 3));

            await Assert.That(withoutTabs).IsEqualTo(PInvoke.HTCAPTION);
            await Assert.That(tabs).IsEqualTo($"    {PInvoke.HTCAPTION} {PInvoke.HTCAPTION}");
            await Assert.That(arrows).IsEqualTo("   ");

            uint? HitTest(int x) => MainWindowProcedure.HitTest(app.Window.TitleBar, new Point(x, 54), 870, isMaximized: false, 96);
        }

        [Test]
        [RunOn(OS.Windows)]
        [SupportedOSPlatform("windows10.0.19041")]
        public async Task TabsOfBothPanesTakeTheMouse()
        {
            using var app = new TestApp(new TestPlatform(), new Size(870, 600));
            app.ShowMainPage();
            var right = new TabList(app.App);
            app.App.Pane = new Pane(new Pane(app.App.ActiveTabs), new Pane(right));
            app.OpenTab("a");
            app.OpenTab("b", tabs: right);

            var hits = string.Join(' ', HitTest(100), HitTest(480), HitTest(800));

            await Assert.That(hits).IsEqualTo($"  {PInvoke.HTCAPTION}");

            uint? HitTest(int x) => MainWindowProcedure.HitTest(app.Window.TitleBar, new Point(x, 54), 870, isMaximized: false, 96);
        }

        [Test]
        public async Task HitsGoByTheLastPresentedFrame()
        {
            using var app = new TestApp(new TestPlatform(), new Size(765, 464));
            app.ShowMainPage();

            using var renderer = app.CreateRenderer();

            app.RunFrame();
            var first = app.Window.TitleBar;

            app.Window.RequestFrame(new Size(1200, 900), 1.5f);
            var requested = app.Window.TitleBar;

            app.RunFrame();
            var presented = app.Window.TitleBar;

            await Assert.That(first).IsEqualTo(new TitleBar
            {
                Height = 70,
                Logo = new Rectangle(6, 6, 58, 58),
                MenuBar = new Rectangle(70, 0, first.MenuBar.Width, 35),
                AppButton = new Rectangle(585, 0, 45, 35),
                Minimize = new Rectangle(630, 0, 45, 35),
                Maximize = new Rectangle(675, 0, 45, 35),
                Close = new Rectangle(720, 0, 45, 35),
            });

            await Assert.That(requested).IsEqualTo(first);

            await Assert.That(presented).IsEqualTo(new TitleBar
            {
                Height = 105,
                Logo = new Rectangle(9, 9, 87, 87),
                MenuBar = new Rectangle(105, 0, presented.MenuBar.Width, 52),
                AppButton = new Rectangle(932, 0, 67, 52),
                Minimize = new Rectangle(999, 0, 67, 52),
                Maximize = new Rectangle(1066, 0, 67, 52),
                Close = new Rectangle(1133, 0, 67, 52),
            });
        }
    }
}
