using System.Drawing;
using System.Runtime.Versioning;
using System.Threading.Tasks;
using Source2Viewer.Platform;
using TUnit.Core.Enums;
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
        [Arguments(8, 20, false, PInvoke.HTLEFT)]
        [Arguments(9, 20, false, PInvoke.HTCAPTION)]
        [Arguments(1263, 20, false, PInvoke.HTCLOSE)]
        [Arguments(1264, 20, false, PInvoke.HTRIGHT)]
        [Arguments(1271, 47, false, PInvoke.HTRIGHT)]
        [Arguments(1200, 20, false, PInvoke.HTMAXBUTTON)]
        [Arguments(1150, 20, false, PInvoke.HTMINBUTTON)]
        [Arguments(1130, 20, false, PInvoke.HTCAPTION)]
        [Arguments(1250, 34, false, PInvoke.HTCLOSE)]
        [Arguments(1250, 35, false, PInvoke.HTCAPTION)]
        [Arguments(600, 47, false, PInvoke.HTCAPTION)]
        [Arguments(600, 48, false, null)]
        [Arguments(0, 48, false, null)]
        [Arguments(0, 0, true, PInvoke.HTCAPTION)]
        [Arguments(600, 0, true, PInvoke.HTCAPTION)]
        [Arguments(1150, 0, true, PInvoke.HTMINBUTTON)]
        [Arguments(1200, 0, true, PInvoke.HTMAXBUTTON)]
        [Arguments(1271, 0, true, PInvoke.HTCLOSE)]
        [Arguments(1271, 34, true, PInvoke.HTCLOSE)]
        [Arguments(600, 48, true, null)]
        public Task WindowsIsToldWhatIsUnderThePointer(int x, int y, bool isMaximized, uint? expected)
            => CheckHit(new Point(x, y), isMaximized, 96, expected);

        // At 144 DPI, the frame is 5 and the padding 6 pixels wide
        [Test]
        [RunOn(OS.Windows)]
        [SupportedOSPlatform("windows10.0.19041")]
        [Arguments(5, 6, PInvoke.HTTOPLEFT)]
        [Arguments(6, 6, PInvoke.HTTOP)]
        [Arguments(1266, 0, PInvoke.HTTOP)]
        [Arguments(1267, 0, PInvoke.HTTOPRIGHT)]
        [Arguments(600, 7, PInvoke.HTCAPTION)]
        [Arguments(11, 20, PInvoke.HTLEFT)]
        [Arguments(12, 20, PInvoke.HTCAPTION)]
        [Arguments(1260, 20, PInvoke.HTCLOSE)]
        [Arguments(1261, 20, PInvoke.HTRIGHT)]
        [Arguments(1260, 52, PInvoke.HTCAPTION)]
        [Arguments(600, 71, PInvoke.HTCAPTION)]
        [Arguments(600, 72, null)]
        public Task EdgesGrowWithTheScale(int x, int y, uint? expected)
            => CheckHit(new Point(x, y), isMaximized: false, 144, expected);

        [SupportedOSPlatform("windows10.0.19041")]
        private static async Task CheckHit(Point point, bool isMaximized, uint dpi, uint? expected)
        {
            const int Width = 1272;

            var hit = MainWindowProcedure.HitTest(TitleBar.Create(Width, dpi / 96f), point, Width, isMaximized, dpi);

            await Assert.That(hit).IsEqualTo(expected);
        }

        [Test]
        public async Task HitsGoByTheLastPresentedFrame()
        {
            using var app = new TestApp(new TestPlatform(), new Size(765, 464));
            using var renderer = app.CreateRenderer();

            app.UiThread.RunFrame(TimeSpan.Zero);
            await Assert.That(app.Window.TitleBar).IsEqualTo(TitleBar.Create(765, 1));

            app.Window.RequestFrame(new Size(1200, 900), 1.5f);
            await Assert.That(app.Window.TitleBar).IsEqualTo(TitleBar.Create(765, 1));

            app.UiThread.RunFrame(TimeSpan.Zero);
            await Assert.That(app.Window.TitleBar).IsEqualTo(TitleBar.Create(1200, 1.5f));
        }
    }
}
