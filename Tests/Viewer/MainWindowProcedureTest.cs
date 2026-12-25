using System.ComponentModel;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Threading.Tasks;
using Source2Viewer.Platform;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Tests.Viewer
{
    [NotInParallel(nameof(MainWindowProcedure))]
    public class MainWindowProcedureTest
    {
        /// <summary>A window of Windows that never shows, with the window procedure in front of its own.</summary>
        [SupportedOSPlatform("windows10.0.19041")]
        private sealed unsafe class HiddenWindow : IDisposable
        {
            private readonly HWND Handle;

            public PlatformWindow Window { get; } = new(1, 1);

            /// <summary>Place of the content on the screen.</summary>
            public Rectangle Content
            {
                get
                {
                    var origin = Point.Empty;
                    PInvoke.ScreenToClient(Handle, ref origin);
                    PInvoke.GetClientRect(Handle, out var client);
                    return new Rectangle(-origin.X, -origin.Y, client.Width, client.Height);
                }
            }

            public HiddenWindow(Rectangle bounds, bool isMaximized)
            {
                var style = WINDOW_STYLE.WS_OVERLAPPEDWINDOW;

                if (isMaximized)
                {
                    style |= WINDOW_STYLE.WS_MAXIMIZE;
                }

                fixed (char* className = "STATIC")
                {
                    Handle = PInvoke.CreateWindowEx(0, className, null, style, bounds.X, bounds.Y, bounds.Width, bounds.Height, HWND.Null, HMENU.Null, HINSTANCE.Null, null);
                }

                if (Handle.IsNull)
                {
                    throw new Win32Exception(Marshal.GetLastPInvokeError());
                }

                MainWindowProcedure.Attach(Window, Handle, Size.Empty);
                UpdateFrame();
            }

            /// <summary>Makes Windows ask for the size of the content again.</summary>
            public void UpdateFrame() => PInvoke.SetWindowPos(Handle, HWND.Null, 0, 0, 0, 0,
                SET_WINDOW_POS_FLAGS.SWP_FRAMECHANGED | SET_WINDOW_POS_FLAGS.SWP_NOMOVE | SET_WINDOW_POS_FLAGS.SWP_NOSIZE
                | SET_WINDOW_POS_FLAGS.SWP_NOZORDER | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE);

            /// <summary>Asks what is at a point on the screen.</summary>
            public nint HitTest(Point point) => PInvoke.SendMessage(Handle, PInvoke.WM_NCHITTEST, 0, (point.Y << 16) | (point.X & 0xFFFF));

            /// <summary>Sends a message without parameters to the window.</summary>
            public void Send(uint message) => PInvoke.SendMessage(Handle, message, 0, 0);

            public void Dispose()
            {
                PInvoke.DestroyWindow(Handle);
                Window.Dispose();
            }
        }

        private static readonly Rectangle Bounds = new(100, 60, 1280, 800);

        [Test]
        public async Task ContentStartsAtTheTopEdge()
        {
            if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 19041))
            {
                Skip.Test("Other systems have their own frame");
                return;
            }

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
            if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 19041))
            {
                Skip.Test("Other systems have their own frame");
                return;
            }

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

            // A taskbar that hides itself takes a gap
            await Assert.That(workArea.Height - content.Height).IsBetween(0, 2);
        }

        [Test]
        public async Task HitsWorkLeftOfAndAboveThePrimaryMonitor()
        {
            if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 19041))
            {
                Skip.Test("Only Windows asks for it");
                return;
            }

            nint bar;
            nint close;

            using (var window = new HiddenWindow(new Rectangle(-700, -500, 1280, 800), isMaximized: false))
            {
                var content = window.Content;
                window.Window.OnPresented(content.Size, TitleBar.Create(content.Width, 1));

                bar = window.HitTest(new Point(content.Left + 100, content.Top + 20));
                close = window.HitTest(new Point(content.Right - 20, content.Top + 20));
            }

            await Assert.That(bar).IsEqualTo((nint)PInvoke.HTCAPTION);
            await Assert.That(close).IsEqualTo((nint)PInvoke.HTCLOSE);
        }

        [Test]
        public async Task NewScaleWithTheSameSizeNeedsAFrame()
        {
            if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 19041))
            {
                Skip.Test("Other systems have their own frame");
                return;
            }

            float scale;
            float restoredScale;
            bool isWaiting;

            using (var window = new HiddenWindow(Bounds, isMaximized: false))
            {
                var platformWindow = window.Window;
                scale = platformWindow.Scale;

                platformWindow.RequestFrame(platformWindow.Size, scale * 2);
                platformWindow.OnPresented(platformWindow.Size, default);
                window.UpdateFrame();

                restoredScale = platformWindow.Scale;
                isWaiting = !platformWindow.FramePresented.WaitOne(0);
            }

            await Assert.That(restoredScale).IsEqualTo(scale);
            await Assert.That(isWaiting).IsTrue();
        }

        [Test]
        public async Task PaintMessageNeedsAFrame()
        {
            if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 19041))
            {
                Skip.Test("Only Windows sends it");
                return;
            }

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
            if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 19041))
            {
                Skip.Test("Only Windows sends these messages");
                return;
            }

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

            // Without the video of SDL, every display has the usual refresh rate
            var usual = TimeSpan.FromSeconds(1 / 60f);
            await Assert.That(afterDisplayChange).IsEqualTo(usual);
            await Assert.That(afterMove).IsEqualTo(usual);
        }
    }
}
