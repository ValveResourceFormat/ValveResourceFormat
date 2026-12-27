using System.Drawing;
using System.Runtime.Versioning;
using System.Threading.Tasks;
using TUnit.Core.Enums;
using ValveResourceFormat.App.Platform;
using ValveResourceFormat.UI.Drawing;
using Windows.Win32;
using Windows.Win32.Graphics.Gdi;

namespace Tests.Viewer
{
    [NotInParallel(nameof(MainWindowProcedure))]
    [RunOn(OS.Windows)]
    [SupportedOSPlatform("windows10.0.19041")]
    public class MainWindowProcedureTest
    {
        private static readonly Rectangle Bounds = new(100, 60, 1280, 800);

        [Test]
        public async Task ContentStartsAtTheTopEdge()
        {
            Rectangle content;

            using (var window = new HiddenWindow(Bounds, isMaximized: false))
            {
                content = window.Content;
            }

            await Assert.That(content).IsEqualTo(new Rectangle(104, 60, 1272, 796));
        }

        [Test]
        public async Task MaximizedContentFillsTheWorkArea()
        {
            Rectangle content;
            Rectangle workArea;

            using (var window = new HiddenWindow(Bounds, isMaximized: true))
            {
                content = window.Content;
                var monitor = PInvoke.MonitorFromRect(content, MONITOR_FROM_FLAGS.MONITOR_DEFAULTTONEAREST);
                workArea = WindowsPlatform.GetMonitorInfo(monitor).rcWork;
            }

            await Assert.That(content.Location).IsEqualTo(workArea.Location);
            await Assert.That(content.Width).IsEqualTo(workArea.Width);

            // An auto-hidden taskbar needs a gap
            await Assert.That(workArea.Height - content.Height).IsBetween(0, 2);
        }

        [Test]
        public async Task HitsWorkLeftOfAndAboveThePrimaryMonitor()
        {
            nint bar;
            nint close;

            using (var window = new HiddenWindow(new Rectangle(-700, -500, 1280, 800), isMaximized: false))
            {
                var content = window.Content;
                var titleBar = new TitleBar { Height = 70 };
                titleBar.Add(new Rectangle(content.Width - 45, 0, 45, 35), TitleBarPart.Close);
                window.Window.OnPresented(content.Size, titleBar);

                bar = window.HitTest(new Point(content.Left + 100, content.Top + 20));
                close = window.HitTest(new Point(content.Right - 20, content.Top + 20));
            }

            await Assert.That(bar).IsEqualTo((nint)PInvoke.HTCAPTION);
            await Assert.That(close).IsEqualTo((nint)PInvoke.HTCLOSE);
        }

        [Test]
        public async Task ButtonActsWhenPressAndReleaseAreOnIt()
        {
            bool same, twice, fromAnother, onAnother, outside;

            using (var window = new HiddenWindow(Bounds, isMaximized: false))
            {
                var titleBar = new TitleBar { Height = 70 };
                titleBar.Add(new Rectangle(1092, 0, 45, 35), TitleBarPart.Minimize);
                titleBar.Add(new Rectangle(1227, 0, 45, 35), TitleBarPart.Close);
                window.Window.OnPresented(window.Content.Size, titleBar);

                var close = new Point(1250, 20);
                var other = new Point(1110, 20);

                same = window.ClosesByClick(close, close);
                twice = window.ClosesByClick(close, close);
                fromAnother = window.ClosesByClick(other, close);
                onAnother = window.ClosesByClick(close, other);
                outside = window.ClosesByClick(close, new Point(1250, -30));
            }

            await Assert.That(same).IsTrue();
            await Assert.That(twice).IsTrue();
            await Assert.That(fromAnother).IsFalse();
            await Assert.That(onAnother).IsFalse();
            await Assert.That(outside).IsFalse();
        }

        [Test]
        public async Task NewScaleWithTheSameSizeNeedsAFrame()
        {
            float scale;
            float restoredScale;
            bool isWaiting;

            using (var window = new HiddenWindow(Bounds, isMaximized: false))
            {
                var platformWindow = window.Window;
                scale = platformWindow.Scale;

                platformWindow.RequestFrame(platformWindow.Size, scale * 2);
                platformWindow.OnPresented(platformWindow.Size, new TitleBar());
                window.UpdateFrame();

                restoredScale = platformWindow.Scale;
                isWaiting = !platformWindow.FramePresented.WaitOne(0);
            }

            await Assert.That(restoredScale).IsEqualTo(scale);
            await Assert.That(isWaiting).IsTrue();
        }

        [Test]
        public async Task WindowGrowsWithTheSmallestWidthOfTheTitleBar()
        {
            Rectangle wide;
            Rectangle grown;

            using (var window = new HiddenWindow(new Rectangle(100, 60, 508, 400), isMaximized: false))
            {
                window.PresentTitleBar(490);
                wide = window.Content;
                window.PresentTitleBar(520);
                grown = window.Content;
            }

            await Assert.That(wide).IsEqualTo(new Rectangle(104, 60, 500, 396));
            await Assert.That(grown).IsEqualTo(wide with { Width = 520 });
        }

        [Test]
        public async Task RightAltWithCtrlIsAltGr()
        {
            var results = new List<bool>();

            using (var window = new HiddenWindow(Bounds, isMaximized: false))
            {
                foreach (var holdsCtrl in new[] { false, true, false })
                {
                    window.PressRightAlt(holdsCtrl);
                    results.Add(window.Window.HasAltGr);
                }
            }

            await Assert.That(string.Join(' ', results)).IsEqualTo("False True False");
        }

        [Test]
        public async Task PaintMessageNeedsAFrame()
        {
            var frames = 0;

            using (var window = new HiddenWindow(Bounds, isMaximized: false))
            {
                window.Window.FrameNeeded = () => frames++;
                window.Send(PInvoke.WM_PAINT);
            }

            await Assert.That(frames).IsEqualTo(1);
        }

        [Test]
        public async Task RefreshIntervalFollowsTheDisplay()
        {
            TimeSpan afterDisplayChange;
            TimeSpan afterMove;

            using (var window = new HiddenWindow(Bounds, isMaximized: false))
            {
                window.Window.RefreshInterval = TimeSpan.Zero;
                window.Send(PInvoke.WM_DISPLAYCHANGE);
                afterDisplayChange = window.Window.RefreshInterval;

                window.Window.RefreshInterval = TimeSpan.Zero;
                window.UpdateFrame();
                afterMove = window.Window.RefreshInterval;
            }

            // Without the SDL video subsystem, every display has the usual refresh rate
            var usual = TimeSpan.FromSeconds(1 / 60f);
            await Assert.That(afterDisplayChange).IsEqualTo(usual);
            await Assert.That(afterMove).IsEqualTo(usual);
        }
    }
}
