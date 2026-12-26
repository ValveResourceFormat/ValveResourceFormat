using System.Drawing;
using System.Threading.Tasks;
using Source2Viewer.Drawing;
using Source2Viewer.Main;
using Source2Viewer.Platform;
using Source2Viewer.Shell;

namespace Tests.Viewer
{
    public class TitleBarTest
    {
        // Answers to WM_NCHITTEST
        private const uint Caption = 2;
        private const uint MinimizeButton = 8;
        private const uint MaximizeButton = 9;
        private const uint Left = 10;
        private const uint Right = 11;
        private const uint Top = 12;
        private const uint TopLeft = 13;
        private const uint TopRight = 14;
        private const uint CloseButton = 20;

        [Test]
        [Arguments(1f, 48, 45, 35)]
        [Arguments(1.25f, 60, 56, 43)]
        [Arguments(1.5f, 72, 67, 52)]
        public async Task ButtonsEndAtTheRightEdge(float scale, int barHeight, int buttonWidth, int buttonHeight)
        {
            var titleBar = TitleBar.Create(1272, scale);
            var buttonSize = new Size(buttonWidth, buttonHeight);

            await Assert.That(titleBar.Height).IsEqualTo(barHeight);
            await Assert.That(titleBar.Close).IsEqualTo(new Rectangle(new Point(1272 - buttonWidth, 0), buttonSize));
            await Assert.That(titleBar.Maximize).IsEqualTo(new Rectangle(new Point(1272 - 2 * buttonWidth, 0), buttonSize));
            await Assert.That(titleBar.Minimize).IsEqualTo(new Rectangle(new Point(1272 - 3 * buttonWidth, 0), buttonSize));
        }

        [Test]
        [Arguments(0, 0, false, TopLeft)]
        [Arguments(4, 4, false, TopLeft)]
        [Arguments(5, 4, false, Top)]
        [Arguments(1267, 0, false, Top)]
        [Arguments(1268, 0, false, TopRight)]
        [Arguments(1271, 4, false, TopRight)]
        [Arguments(600, 4, false, Top)]
        [Arguments(600, 5, false, Caption)]
        [Arguments(4, 5, false, Left)]
        [Arguments(-1, 20, false, Left)]
        [Arguments(8, 20, false, Left)]
        [Arguments(9, 20, false, Caption)]
        [Arguments(1263, 20, false, CloseButton)]
        [Arguments(1264, 20, false, Right)]
        [Arguments(1271, 47, false, Right)]
        [Arguments(1200, 20, false, MaximizeButton)]
        [Arguments(1150, 20, false, MinimizeButton)]
        [Arguments(1130, 20, false, Caption)]
        [Arguments(1250, 34, false, CloseButton)]
        [Arguments(1250, 35, false, Caption)]
        [Arguments(600, 47, false, Caption)]
        [Arguments(600, 48, false, null)]
        [Arguments(0, 48, false, null)]
        [Arguments(0, 0, true, Caption)]
        [Arguments(600, 0, true, Caption)]
        [Arguments(1150, 0, true, MinimizeButton)]
        [Arguments(1200, 0, true, MaximizeButton)]
        [Arguments(1271, 0, true, CloseButton)]
        [Arguments(1271, 34, true, CloseButton)]
        [Arguments(600, 48, true, null)]
        public Task WindowsIsToldWhatIsUnderThePointer(int x, int y, bool isMaximized, uint? expected)
            => CheckHit(new Point(x, y), isMaximized, 96, expected);

        // At 144 DPI, the frame is 5 and the padding 6 pixels wide
        [Test]
        [Arguments(5, 6, TopLeft)]
        [Arguments(6, 6, Top)]
        [Arguments(1266, 0, Top)]
        [Arguments(1267, 0, TopRight)]
        [Arguments(600, 7, Caption)]
        [Arguments(11, 20, Left)]
        [Arguments(12, 20, Caption)]
        [Arguments(1260, 20, CloseButton)]
        [Arguments(1261, 20, Right)]
        [Arguments(1260, 52, Caption)]
        [Arguments(600, 71, Caption)]
        [Arguments(600, 72, null)]
        public Task EdgesGrowWithTheScale(int x, int y, uint? expected)
            => CheckHit(new Point(x, y), isMaximized: false, 144, expected);

        private static async Task CheckHit(Point point, bool isMaximized, uint dpi, uint? expected)
        {
            if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 19041))
            {
                Skip.Test("Only Windows asks for it");
                return;
            }

            const int Width = 1272;

            var hit = MainWindowProcedure.HitTest(TitleBar.Create(Width, dpi / 96f), point, Width, isMaximized, dpi);

            await Assert.That(hit).IsEqualTo(expected);
        }

        [Test]
        public async Task HitsGoByTheLastPresentedFrame()
        {
            var platform = new TestPlatform();
            using var window = new PlatformWindow(1, 1);
            window.RequestFrame(new Size(765, 464), 1);

            var app = new App(platform);
            app.Windows.Add(new AppWindow(app, window));
            var uiThread = new UiThread(app);
            using var renderer = new UiRenderer(platform, window, app.Fonts);

            uiThread.RunFrame(renderer, TimeSpan.Zero);
            await Assert.That(window.TitleBar).IsEqualTo(TitleBar.Create(765, 1));

            window.RequestFrame(new Size(1200, 900), 1.5f);
            await Assert.That(window.TitleBar).IsEqualTo(TitleBar.Create(765, 1));

            uiThread.RunFrame(renderer, TimeSpan.Zero);
            await Assert.That(window.TitleBar).IsEqualTo(TitleBar.Create(1200, 1.5f));
        }
    }
}
