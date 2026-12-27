using System.Drawing;
using System.Linq;
using System.Runtime.Versioning;
using System.Threading.Tasks;
using SDL;
using TUnit.Core.Enums;
using ValveResourceFormat.App.Platform;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;
using Windows.Win32;

namespace Tests.Viewer
{
    /// <summary>Tests of the mouse on the buttons in the title bar, from the message of Windows to the drawn frame.</summary>
    [NotInParallel(nameof(MainWindowProcedure))]
    [RunOn(OS.Windows)]
    [SupportedOSPlatform("windows10.0.19041")]
    public sealed class TitleBarMouseTest : IDisposable
    {
        /// <summary>Buttons of the system, which Windows asks for.</summary>
        private static readonly string[] ButtonNames = ["Minimize", "Maximize", "Close"];

        /// <summary>Point of the content below the title bar.</summary>
        private static readonly Point InContent = new(500, 400);

        private readonly TestPlatform Platform = new();
        private readonly TestApp TestApp;

        private TestInput Input => TestApp.Input;

        private UiWindow Content => TestApp.App.Windows[0].Content;

        public TitleBarMouseTest()
        {
            TestApp = new TestApp(Platform, new Size(765, 464));
        }

        public void Dispose() => TestApp.Dispose();

        /// <summary>Shows the main page in a native window, which only the thread of the caller can use and dispose.</summary>
        private HiddenWindow ShowWindow()
        {
            var window = new HiddenWindow(new Rectangle(100, 60, 1280, 800), isMaximized: false, TestApp.Window);
            TestApp.ShowMainPage();
            return window;
        }

        private Control Find(string name) => Content.Describe().Single(entry => entry.Name == name).Control;

        private Point GetMiddle(string name)
        {
            var place = Find(name).Place;
            return place.Location + place.Size / 2;
        }

        /// <summary>Runs a frame, and gets the name and color of each filled button.</summary>
        private string GetFills()
        {
            TestApp.RunFrame();
            var fills = new List<string>();

            foreach (var name in ButtonNames)
            {
                var place = Find(name).Place;
                var edges = new Vector4(place.Left, place.Top, place.Right, place.Bottom);

                foreach (var rect in Content.DrawList.Rects)
                {
                    if (rect.Place == edges && rect.LineWidth == 0)
                    {
                        var color = rect.TopLeftColor;
                        fills.Add($"{name} {color & 0xFF},{color >> 8 & 0xFF},{color >> 16 & 0xFF}");
                    }
                }
            }

            return string.Join(' ', fills);
        }

        [Test]
        public async Task OnlyTheButtonUnderThePointerIsFilled()
        {
            var highlight = "170,170,170";
            var fills = new List<string>();

            using (var window = ShowWindow())
            {
                fills.Add(GetFills());

                foreach (var name in ButtonNames)
                {
                    window.MoveOnFrame(GetMiddle(name));
                    fills.Add(GetFills());
                }

                window.MoveOnFrame(GetMiddle("Discord") - new Size(100, 0));
                fills.Add(GetFills());
            }

            await Assert.That(string.Join('|', fills)).IsEqualTo($"|Minimize {highlight}|Maximize {highlight}|Close 240,20,20|");
        }

        [Test]
        public async Task ButtonIsNotFilledOnAnEdgeThatResizes()
        {
            var fills = new List<string>();

            using (var window = ShowWindow())
            {
                foreach (var name in ButtonNames)
                {
                    window.MoveOnFrame(GetMiddle(name));
                    TestApp.RunFrame();
                    window.MoveOnFrame(GetMiddle(name) with { Y = 2 });
                    fills.Add(GetFills());
                }

                window.MoveOnFrame(GetMiddle("Close"));
                TestApp.RunFrame();
                window.MoveOnFrame(GetMiddle("Close") with { X = window.Content.Width - 3 });
                fills.Add(GetFills());
            }

            await Assert.That(string.Concat(fills)).IsEmpty();
        }

        [Test]
        public async Task FillEndsWhenThePointerIsNoLongerThere()
        {
            string filled, afterLeaving, afterMoveInContent, afterWindowChange;

            using (var window = ShowWindow())
            {
                var close = GetMiddle("Close");

                window.MoveOnFrame(close);
                filled = GetFills();
                window.Send(PInvoke.WM_NCMOUSELEAVE);
                afterLeaving = GetFills();

                window.MoveOnFrame(close);
                TestApp.RunFrame();
                window.Move(InContent);
                afterMoveInContent = GetFills();

                // The real pointer is never over a hidden window
                window.MoveOnFrame(close);
                TestApp.RunFrame();
                window.UpdateFrame();
                afterWindowChange = GetFills();
            }

            await Assert.That(filled).IsNotEmpty();
            await Assert.That(afterLeaving).IsEmpty();
            await Assert.That(afterMoveInContent).IsEmpty();
            await Assert.That(afterWindowChange).IsEmpty();
        }

        [Test]
        public async Task PositionFromSdlFillsNoButton()
        {
            var fills = new List<string>();

            using (var window = ShowWindow())
            {
                var close = GetMiddle("Close");
                var right = window.Content.Width - 3;

                foreach (var point in new[] { close, close with { X = right }, close with { Y = 2 }, new Point(right, 2) })
                {
                    Input.MoveTo(point);
                    fills.Add(GetFills());

                    Input.Press(SDLButton.SDL_BUTTON_RIGHT);
                    Input.Release(SDLButton.SDL_BUTTON_RIGHT);
                    fills.Add(GetFills());
                }

                // A drag from the content that ends on the edge
                Input.MoveTo(InContent);
                Input.Press();
                Input.MoveTo(close with { X = right });
                Input.Release();
                fills.Add(GetFills());
            }

            await Assert.That(string.Concat(fills)).IsEmpty();
        }

        [Test]
        public async Task LateEventsOfSdlDoNotEndTheFill()
        {
            string late, afterMoveInContent;

            using (var window = ShowWindow())
            {
                window.MoveOnFrame(GetMiddle("Close"));
                Input.MoveTo(InContent);
                Input.Send(SDL_EventType.SDL_EVENT_WINDOW_MOUSE_LEAVE);
                late = GetFills();

                window.Move(InContent);
                Input.MoveTo(InContent);
                afterMoveInContent = GetFills();
            }

            await Assert.That(late).IsEqualTo("Close 240,20,20");
            await Assert.That(afterMoveInContent).IsEmpty();
        }

        [Test]
        public async Task DragFromTheContentGoesOnOverTheTitleBar()
        {
            var inputs = new List<InputEvent>();
            Point close;

            using (ShowWindow())
            {
                close = GetMiddle("Close");
                Input.MoveTo(InContent);
                Input.Press();
                Input.MoveTo(close);
                TestApp.Window.TakeInputs(inputs);
            }

            await Assert.That(inputs[^1].Position).IsEqualTo(close);
        }

        [Test]
        [Arguments(SDLButton.SDL_BUTTON_LEFT)]
        [Arguments(SDLButton.SDL_BUTTON_MIDDLE)]
        [Arguments(SDLButton.SDL_BUTTON_RIGHT)]
        public async Task DragFromTheContentFillsNoButton(SDLButton button)
        {
            var fills = new List<string>();

            using (var window = ShowWindow())
            {
                var close = GetMiddle("Close");

                Input.MoveTo(InContent);
                Input.Press(button);

                foreach (var point in new[] { GetMiddle("Discord"), close, close with { X = window.Content.Width - 3 }, close with { Y = 2 } })
                {
                    Input.MoveTo(point);
                    fills.Add(GetFills());
                }

                Input.Release(button);
                fills.Add(GetFills());
            }

            await Assert.That(string.Concat(fills)).IsEmpty();
        }

        [Test]
        public async Task ButtonLooksPressedWhileThePointerIsOnIt()
        {
            string pressed, onAnother, back, other;

            using (var window = ShowWindow())
            {
                window.Press(GetMiddle("Close"));
                pressed = GetFills();

                window.Move(GetMiddle("Maximize"));
                onAnother = GetFills();

                window.Move(GetMiddle("Close"));
                back = GetFills();

                window.Release(InContent);
                window.Press(GetMiddle("Maximize"));
                other = GetFills();
                window.Release(InContent);
            }

            await Assert.That(pressed).IsEqualTo("Close 244,79,79");
            await Assert.That(onAnother).IsEmpty();
            await Assert.That(back).IsEqualTo(pressed);
            await Assert.That(other).IsEqualTo("Maximize 128,128,128");
        }

        [Test]
        public async Task ClickOnDiscordOpensTheInvitation()
        {
            using (ShowWindow())
            {
                Input.Click(Find("Discord"));
                Input.Click(Find("Discord"));
                TestApp.RunFrame();
                TestApp.RunUntil(() => Platform.OpenedUrls.Count == 2);
            }

            await Assert.That(string.Join(' ', Platform.OpenedUrls)).IsEqualTo("https://discord.gg/s9QQ7Wg7r4 https://discord.gg/s9QQ7Wg7r4");
        }

        [Test]
        public async Task PressThatEndsElsewhereDoesNothing()
        {
            using (var window = ShowWindow())
            {
                var discord = GetMiddle("Discord");

                Input.MoveTo(discord);
                Input.Press();
                Input.MoveTo(GetMiddle("Settings"));
                Input.Release();

                window.Press(GetMiddle("Minimize"));
                window.Release(discord);

                // Another program can take the mouse from the window
                window.Press(GetMiddle("Minimize"));
                PInvoke.ReleaseCapture();
                window.Release(GetMiddle("Minimize"));

                TestApp.RunFrame();
                TestApp.RunFrame();
            }

            await Assert.That(TestApp.App.Jobs.IsIdle).IsTrue();
            await Assert.That(Platform.OpenedUrls).IsEmpty();
        }

        [Test]
        public async Task OtherButtonsDuringAPressDoNotReachSdl()
        {
            var kept = new List<bool>();

            using (var window = ShowWindow())
            {
                uint[] messages = [PInvoke.WM_RBUTTONDOWN, PInvoke.WM_RBUTTONUP, PInvoke.WM_MBUTTONDOWN, PInvoke.WM_MBUTTONUP, PInvoke.WM_XBUTTONDOWN, PInvoke.WM_XBUTTONUP];
                window.Press(GetMiddle("Minimize"));

                foreach (var message in messages)
                {
                    kept.Add(window.IsKeptFromSdl(message));
                }

                window.Release(InContent);
                kept.Add(window.IsKeptFromSdl(PInvoke.WM_RBUTTONDOWN));
            }

            await Assert.That(string.Join(' ', kept)).IsEqualTo("True True True True True True False");
        }

        private bool IsMenuOpen => Content.Describe().Exists(static entry => entry.Role == Role.Menu);

        private void OpenMenu()
        {
            Input.Click(Find("File"));
            TestApp.RunFrame();
        }

        [Test]
        [Arguments(PInvoke.WM_NCLBUTTONDOWN)]
        [Arguments(PInvoke.WM_NCLBUTTONDBLCLK)]
        [Arguments(PInvoke.WM_NCRBUTTONDOWN)]
        [Arguments(PInvoke.WM_NCMBUTTONDOWN)]
        public async Task PressOnTheFrameOnlyClosesAnOpenMenu(uint message)
        {
            bool wasOpen, isKept, isOpen, isKeptWithoutMenu;

            using (var window = ShowWindow())
            {
                OpenMenu();
                wasOpen = IsMenuOpen;
                isKept = window.IsKeptFromSdl(message);
                TestApp.RunFrame();
                isOpen = IsMenuOpen;
                isKeptWithoutMenu = window.IsKeptFromSdl(message);
            }

            await Assert.That(wasOpen).IsTrue();
            await Assert.That(isKept).IsTrue();
            await Assert.That(isOpen).IsFalse();
            await Assert.That(isKeptWithoutMenu).IsFalse();
        }

        [Test]
        [Arguments(PInvoke.WM_NCLBUTTONDOWN)]
        [Arguments(PInvoke.WM_NCRBUTTONDOWN)]
        [Arguments(PInvoke.WM_NCMBUTTONDOWN)]
        public async Task PressOnTheFrameLeavesTheMenuBarAndStillWorks(uint message)
        {
            string? focused, afterPress;
            bool isKept;

            using (var window = ShowWindow())
            {
                Input.Type(SDL_Keycode.SDLK_F10);
                TestApp.RunFrame();
                focused = GetFocused();
                isKept = window.IsKeptFromSdl(message, PInvoke.HTCAPTION);
                TestApp.RunFrame();
                afterPress = GetFocused();
            }

            await Assert.That(focused).IsEqualTo("Menu bar");
            await Assert.That(isKept).IsFalse();
            await Assert.That(afterPress).IsNull();

            string? GetFocused() => Content.Describe().Find(static entry => entry.IsFocused)?.Name;
        }

        [Test]
        public async Task ClickOnCloseOnlyClosesAnOpenMenu()
        {
            bool closedWithMenu, isOpen, closedWithoutMenu;

            using (var window = ShowWindow())
            {
                var close = GetMiddle("Close");

                OpenMenu();
                closedWithMenu = window.ClosesByClick(close, close);
                TestApp.RunFrame();
                isOpen = IsMenuOpen;
                closedWithoutMenu = window.ClosesByClick(close, close);
            }

            await Assert.That(closedWithMenu).IsFalse();
            await Assert.That(isOpen).IsFalse();
            await Assert.That(closedWithoutMenu).IsTrue();
        }

        [Test]
        public async Task SecondClickAfterClosingTheLastTabDoesNotMaximize()
        {
            bool isKept;

            using (var window = ShowWindow())
            {
                window.UpdateMessageTime();
                window.Send(PInvoke.WM_LBUTTONDOWN);
                isKept = window.IsKeptFromSdl(PInvoke.WM_NCLBUTTONDBLCLK, PInvoke.HTCAPTION);
            }

            await Assert.That(isKept).IsTrue();
        }

        [Test]
        [Arguments(false)]
        [Arguments(true)]
        public async Task DoubleClickOnTheFreePartSoonAfterAClickInTheContentMaximizes(bool closesMenu)
        {
            bool isFirstKept, isSecondKept;

            using (var window = ShowWindow())
            {
                window.UpdateMessageTime();
                window.Send(PInvoke.WM_LBUTTONDOWN);

                if (closesMenu)
                {
                    OpenMenu();
                }

                isFirstKept = window.IsKeptFromSdl(PInvoke.WM_NCLBUTTONDOWN, PInvoke.HTCAPTION);
                TestApp.RunFrame();
                isSecondKept = window.IsKeptFromSdl(PInvoke.WM_NCLBUTTONDBLCLK, PInvoke.HTCAPTION);
            }

            await Assert.That(isFirstKept).IsEqualTo(closesMenu);
            await Assert.That(isSecondKept).IsFalse();
        }

        [Test]
        public async Task TabsKeepTheirWidthsWhileThePointerIsOnTheFreePartOfTheBar()
        {
            int before, afterClose, onFreePart, onNextTab, inContent, afterLeaving;

            using (var window = ShowWindow())
            {
                for (var i = 0; i < 10; i++)
                {
                    TestApp.OpenTab($"Tab {i}");
                }

                before = GetWidth();
                var freePart = CloseTab(9);
                afterClose = GetWidth();

                // SDL reports a position on the title bar and then the leaving, before or after the message for the frame
                window.MoveOnFrame(freePart);
                Input.MoveTo(freePart);
                Input.Send(SDL_EventType.SDL_EVENT_WINDOW_MOUSE_LEAVE);
                onFreePart = GetWidth();

                window.Move(GetCloseButton(8));
                onNextTab = GetWidth();

                CloseTab(8);
                window.MoveOnFrame(freePart);
                TestApp.RunFrame();
                window.Move(InContent);
                inContent = GetWidth();

                freePart = CloseTab(7);
                window.MoveOnFrame(freePart);
                TestApp.RunFrame();
                window.Send(PInvoke.WM_NCMOUSELEAVE);
                afterLeaving = GetWidth();
            }

            await Assert.That(before).IsLessThan(120);
            await Assert.That(afterClose).IsEqualTo(before);
            await Assert.That(onFreePart).IsEqualTo(before);
            await Assert.That(onNextTab).IsEqualTo(before);
            await Assert.That(inContent).IsGreaterThan(before);
            await Assert.That(afterLeaving).IsGreaterThan(inContent);

            int GetWidth()
            {
                TestApp.RunFrame();
                return Find("Tab 0").Place.Width;
            }

            Point GetCloseButton(int tab)
            {
                var place = Find($"Tab {tab}").Place;
                return new Point(place.Right - 16, place.Y + 16);
            }

            Point CloseTab(int tab)
            {
                var closeButton = GetCloseButton(tab);
                Input.MoveTo(closeButton);
                Input.Press();
                Input.Release();
                TestApp.RunFrame();
                return closeButton;
            }
        }

        [Test]
        public async Task PressLeavesTheFocus()
        {
            string? focused;

            using (var window = ShowWindow())
            {
                TestApp.OpenTab("First", static ui => ui.Button("Page"));
                Input.Click(Find("Page"));

                foreach (var name in ButtonNames)
                {
                    window.Press(GetMiddle(name));
                    window.Release(InContent);
                }

                TestApp.RunFrame();
                focused = Content.Describe().Find(entry => entry.IsFocused)?.Name;
            }

            await Assert.That(focused).IsEqualTo("Page");
        }
    }
}
