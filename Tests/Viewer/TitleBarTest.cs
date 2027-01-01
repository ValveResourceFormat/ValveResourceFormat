using System.Drawing;
using System.Linq;
using System.Runtime.Versioning;
using System.Threading.Tasks;
using TUnit.Core.Enums;
using ValveResourceFormat.App.Platform;
using ValveResourceFormat.UI.Drawing;
using Windows.Win32;

namespace Tests.Viewer
{
    public class TitleBarTest
    {
        [Test]
        [RunOn(OS.Windows)]
        [SupportedOSPlatform("windows10.0.19041")]
        [Arguments(96u, false)]
        [Arguments(96u, true)]
        [Arguments(144u, false)]
        [Arguments(144u, true)]
        public async Task WindowsIsToldWhichControlIsUnderThePointer(uint dpi, bool isMaximized)
        {
            const int Width = 1272;

            using var app = new TestApp(new TestPlatform(), Size.Empty);
            app.Window.RequestFrame(new Size(Width, 796), dpi / 96f);
            app.ShowMainPage();

            var logo = GetPlace("System menu");
            var minimize = GetPlace("Minimize");
            var bar = GetPlace("Tabs");
            var nameX = (logo.Right + GetPlace("Menu bar").Left) / 2;
            var freeX = (GetPlace("Settings").Right + GetPlace("Discord").Left) / 2;

            var controls = string.Join(' ', HitMiddle("System menu"), HitMiddle("File"), HitMiddle("Settings"), HitMiddle("Discord"));
            var buttons = (HitMiddle("Minimize"), HitMiddle("Maximize"), HitMiddle("Close"));
            var free = (HitTest(nameX, minimize.Bottom / 2), HitTest(freeX, minimize.Bottom / 2), HitTest(minimize.Left, minimize.Bottom), HitTest(freeX, bar.Bottom - 1));
            var topOfButton = HitTest(minimize.Left, 0);
            var belowTheBar = HitTest(freeX, bar.Bottom);
            var expectedTop = isMaximized ? PInvoke.HTMINBUTTON : PInvoke.HTTOP;

            await Assert.That(controls).IsEqualTo("   ");
            await Assert.That(buttons).IsEqualTo((PInvoke.HTMINBUTTON, PInvoke.HTMAXBUTTON, PInvoke.HTCLOSE));
            await Assert.That(free).IsEqualTo((PInvoke.HTCAPTION, PInvoke.HTCAPTION, PInvoke.HTCAPTION, PInvoke.HTCAPTION));
            await Assert.That(topOfButton).IsEqualTo(expectedTop);
            await Assert.That(belowTheBar).IsNull();

            Rectangle GetPlace(string name) => app.Content.Describe().Single(entry => entry.Name == name).Bounds;

            uint? HitMiddle(string name)
            {
                var place = GetPlace(name);
                return HitTest(place.X + place.Width / 2, place.Y + place.Height / 2);
            }

            uint? HitTest(int x, int y) => MainWindowProcedure.HitTest(app.Window.FindInTitleBar(new Point(x, y)), new Point(x, y), Width, isMaximized, dpi);
        }

        [Test]
        public async Task HitsGoByTheLastPresentedFrame()
        {
            using var app = new TestApp(new TestPlatform(), new Size(765, 464));
            app.ShowMainPage();

            using var renderer = app.CreateRenderer();

            app.RunFrame();
            var first = FindParts();

            app.Window.RequestFrame(new Size(1200, 900), 1.5f);
            var requested = FindParts();

            app.RunFrame();
            var presented = FindParts();

            await Assert.That(first).IsEqualTo("Control, Control, Control, Free, Minimize, Maximize, Close, None");
            await Assert.That(requested).IsEqualTo(first);
            await Assert.That(presented).IsEqualTo(first);

            // At the places of the last build, with the point below the tab bar at the end
            string FindParts()
            {
                var discord = GetPlace("Discord");
                var bar = GetPlace("Tabs");

                return string.Join(", ",
                    FindMiddle("System menu"),
                    FindMiddle("File"),
                    FindMiddle("Discord"),
                    Find(discord.Left - 1, discord.Top + discord.Height / 2),
                    FindMiddle("Minimize"),
                    FindMiddle("Maximize"),
                    FindMiddle("Close"),
                    Find(bar.Right - 1, bar.Bottom));
            }

            Rectangle GetPlace(string name) => app.Content.Describe().Single(entry => entry.Name == name).Control.Place;

            TitleBarPart FindMiddle(string name)
            {
                var place = GetPlace(name);
                return Find(place.Left + place.Width / 2, place.Top + place.Height / 2);
            }

            TitleBarPart Find(int x, int y) => app.Window.FindInTitleBar(new Point(x, y));
        }
    }
}
