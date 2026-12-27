using System.Drawing;
using System.Linq;
using System.Runtime.Versioning;
using System.Threading.Tasks;
using SDL;
using TUnit.Core.Enums;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.App.Platform;
using ValveResourceFormat.App.Shell;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;
using Windows.Win32;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Tests.Viewer
{
    /// <summary>Tests of the logo, the keys and the look of the title bar in the main window.</summary>
    public sealed class MainPageTest : IDisposable
    {
        private readonly TestPlatform Platform = new();
        private readonly TestApp TestApp;

        private TestInput Input => TestApp.Input;

        private UiWindow Content => TestApp.App.Windows[0].Content;

        public MainPageTest()
        {
            TestApp = new TestApp(Platform, new Size(765, 464));
            TestApp.ShowMainPage();
            Platform.Calls.Clear();
        }

        public void Dispose() => TestApp.Dispose();

        private Control Find(string name) => Content.Describe().Single(entry => entry.Name == name && entry.Role != Role.Menu).Control;

        private string GetFocused() => Content.Describe().Find(entry => entry.IsFocused)?.Name ?? "None";

        [Test]
        public async Task WindowShowsOnceTheIconsAreThere()
        {
            var platform = new TestPlatform();
            using var app = new TestApp(platform, new Size(765, 464));
            var window = app.App.Windows[0];
            window.BuildContent = new MainPage(app.App, window).Build;

            app.RunFrame();
            var early = string.Join(' ', platform.Calls);
            app.RunUntilIconsShow();

            await Assert.That(early).IsEmpty();
            await Assert.That(string.Join(' ', platform.Calls)).IsEqualTo(nameof(IPlatform.ShowWindow));
            await Assert.That(app.App.FirstFrame.IsCompletedSuccessfully).IsTrue();
        }

        [Test]
        public async Task DiscordOpensTheInvitationByKeys()
        {
            Input.Type(SDL_Keycode.SDLK_TAB);
            Input.Type(SDL_Keycode.SDLK_TAB);
            Input.Type(SDL_Keycode.SDLK_RETURN);
            Input.Type(SDL_Keycode.SDLK_SPACE);
            TestApp.RunFrame();
            TestApp.RunUntil(() => Platform.OpenedUrls.Count == 2);

            await Assert.That(string.Join(' ', Platform.OpenedUrls.Distinct())).IsEqualTo("https://discord.gg/s9QQ7Wg7r4");
            await Assert.That(Platform.OpenedUrls.Count).IsEqualTo(2);
        }

        [Test]
        public async Task TabGoesFromTheMenuBarToTheTabsAndIntoTheContent()
        {
            TestApp.OpenTab("First", static ui => ui.Button("Page"));
            Input.Click(Find("System menu"));

            var focused = new List<string>();

            for (var i = 0; i < 5; i++)
            {
                Input.Type(SDL_Keycode.SDLK_TAB);
                TestApp.RunFrame();
                focused.Add(GetFocused());
            }

            Input.Click(Find("Page"));

            Input.Click(Find("System menu"));
            TestApp.RunFrame();
            focused.Add(GetFocused());

            await Assert.That(string.Join(' ', focused)).IsEqualTo("Menu bar Discord Tabs Page Menu bar Page");
        }

        [Test]
        public async Task AutomationPressesOnlyTheButtonsOfTheApp()
        {
            var entries = Content.Describe();
            List<ControlEntry> pressed = [];
            List<ControlEntry> focused = [];

            TestApp.App.UiQueue.Post(_ =>
            {
                pressed = entries.FindAll(entry => Content.Act(entry, ControlAction.Press));
                focused = entries.FindAll(entry => Content.Act(entry, ControlAction.Focus));
            }, null);
            TestApp.RunFrame();

            await Assert.That(JoinNames(entries)).IsEqualTo("Title bar, System menu, Menu bar, File, Explorer, Find, Settings, About, Discord, Minimize, Maximize, Close, Tabs");
            await Assert.That(JoinNames(pressed)).IsEqualTo("System menu, File, Explorer, Find, Settings, About, Discord");
            await Assert.That(JoinNames(focused)).IsEqualTo("Menu bar, Discord");

            static string JoinNames(List<ControlEntry> entries) => string.Join(", ", entries.Select(static entry => entry.Name));
        }

        [Test]
        [Arguments(SDLButton.SDL_BUTTON_LEFT, true)]
        [Arguments(SDLButton.SDL_BUTTON_RIGHT, true)]
        [Arguments(SDLButton.SDL_BUTTON_MIDDLE, false)]
        public async Task LogoOpensTheSystemMenuOnRelease(SDLButton button, bool opens)
        {
            Input.MoveTo(Find("System menu"));
            Input.Press(button);
            TestApp.RunFrame();
            var afterPress = string.Join(' ', Platform.Calls);

            Input.Release(button);
            TestApp.RunFrame();

            await Assert.That(afterPress).IsEmpty();
            await Assert.That(string.Join(' ', Platform.Calls)).IsEqualTo(opens ? $"{nameof(IPlatform.OpenSystemMenu)} 6,64" : "");
            await Assert.That(Platform.PointerShape).IsEqualTo(PointerShape.Arrow);
        }

        [Test]
        public async Task AnotherButtonDoesNotEndAPress()
        {
            Input.MoveTo(Find("System menu"));
            Input.Press();
            Input.Press(SDLButton.SDL_BUTTON_RIGHT);
            Input.Release(SDLButton.SDL_BUTTON_RIGHT);
            TestApp.RunFrame();
            var held = Platform.Calls.Count;

            Input.Release();
            TestApp.RunFrame();

            await Assert.That(held).IsEqualTo(0);
            await Assert.That(Platform.Calls.Count).IsEqualTo(1);
        }

        [Test]
        public async Task MaximizedWindowOfTheSameSizeHasARestoreButton()
        {
            TestApp.Window.IsMaximized = true;
            TestApp.RunFrame();
            var hasRestore = Content.Describe().Exists(static entry => entry.Name == "Restore");

            TestApp.Window.IsMaximized = false;
            TestApp.RunFrame();

            await Assert.That(hasRestore).IsTrue();
            await Assert.That(Content.Describe().Exists(static entry => entry.Name == "Restore")).IsFalse();
        }

        [Test]
        [Arguments(1f, 58, 16)]
        [Arguments(1.5f, 87, 24)]
        [Arguments(2f, 116, 32)]
        public async Task IconsHaveTheSizeOfTheScale(float scale, int logo, int discord)
        {
            TestApp.Window.RequestFrame(new Size(1000, 600), scale);
            TestApp.RunFrame();
            TestApp.RunUntilIconsShow();

            var logoPlace = Find("System menu").Place;
            var discordPlace = Find("Discord").Place;
            var icons = Content.DrawList.Rects.ToArray();
            var logoIcon = icons.First(static rect => rect.Texture == TextureKind.ColorGlyph).Place;
            var discordIcon = icons.Last(static rect => rect.Texture == TextureKind.ColorGlyph).Place;

            await Assert.That(logoIcon).IsEqualTo(new Vector4(logoPlace.Left, logoPlace.Top, logoPlace.Left + logo, logoPlace.Top + logo));
            await Assert.That(discordIcon.Z - discordIcon.X).IsEqualTo(discord);
            await Assert.That(discordIcon.X).IsEqualTo(discordPlace.Left + (discordPlace.Width - discord) / 2);
            await Assert.That(discordIcon.Y).IsEqualTo(discordPlace.Top + (discordPlace.Height - discord) / 2);
        }

        /// <summary>Gets the rectangles without texture inside of a button.</summary>
        private List<DrawRect> GetBoxes(string name)
        {
            var place = Find(name).Place;
            var boxes = new List<DrawRect>();

            foreach (var rect in Content.DrawList.Rects)
            {
                var isInside = rect.Place.X >= place.Left && rect.Place.Y >= place.Top && rect.Place.Z <= place.Right && rect.Place.W <= place.Bottom;

                if (isInside && rect.Texture == TextureKind.None)
                {
                    boxes.Add(rect);
                }
            }

            return boxes;
        }

        [Test]
        public async Task RestoreHasTwoSquares()
        {
            var maximize = GetBoxes("Maximize");

            TestApp.Window.IsMaximized = true;
            TestApp.RunFrame();
            var restore = GetBoxes("Restore");

            // The square behind shows only its upper and right line
            await Assert.That(maximize.Count).IsEqualTo(4);
            await Assert.That(restore.Count).IsEqualTo(6);
        }

        [Test]
        public async Task FocusOfDiscordShowsAsALineInside()
        {
            var before = GetBoxes("Discord");
            Input.Type(SDL_Keycode.SDLK_TAB);
            Input.Type(SDL_Keycode.SDLK_TAB);
            TestApp.RunFrame();
            var focused = GetBoxes("Discord");
            var place = Find("Discord").Place;

            await Assert.That(before).IsEmpty();
            await Assert.That(focused.Count).IsEqualTo(1);
            await Assert.That(focused[0].LineWidth).IsEqualTo(1);
            await Assert.That(focused[0].Place).IsEqualTo(new Vector4(place.Left, place.Top, place.Right, place.Bottom));
        }

        private static readonly string[] MenuBarItems = ["File", "Explorer", "Find", "Settings", "About"];

        private void Resize(int width, float scale = 1)
        {
            TestApp.Window.RequestFrame(new Size(width, 464), scale);
            TestApp.RunFrame();
        }

        /// <summary>Counts the glyphs inside of an item of the menu bar.</summary>
        private int CountLetters(string name)
        {
            var place = Find(name).Place;
            return Content.DrawList.Rects.ToArray().Count(rect => rect.Texture == TextureKind.Glyph && rect.Place.X >= place.Left && rect.Place.Z <= place.Right && rect.Place.W <= place.Bottom);
        }

        [Test]
        [Arguments(1f)]
        [Arguments(1.25f)]
        [Arguments(1.5f)]
        [Arguments(2f)]
        public async Task AllTextsOfTheMenuBarGoAtOnce(float scale)
        {
            Resize(2000, scale);
            var fullWidth = Find("About").Place.Right + Find("Close").Place.Right - Find("Discord").Place.Left;
            var letters = MenuBarItems.Sum(CountLetters);
            var seen = new List<string>();

            foreach (var width in new[] { fullWidth, fullWidth - 1, fullWidth - 60, fullWidth - 1, fullWidth })
            {
                Resize(width, scale);

                var isBeside = Find("About").Place.Right <= Find("Discord").Place.Left && Find("Close").Place.Right == width;
                seen.Add($"{MenuBarItems.Sum(CountLetters)} {isBeside}");
            }

            var names = string.Concat(MenuBarItems).Length;
            await Assert.That(letters).IsEqualTo(names);
            await Assert.That(string.Join(", ", seen)).IsEqualTo($"{names} True, 0 True, 0 True, 0 True, {names} True");
        }

        [Test]
        [Arguments(96)]
        [Arguments(120)]
        [Arguments(130)]
        [Arguments(168)]
        [Arguments(178)]
        [Arguments(216)]
        public async Task PartsOfTheTitleBarMeetAtEachScale(int dpi)
        {
            TestApp.OpenTab("a", static ui => ui.Add<TestBox>(Role.Label, "Content", nameof(MainPageTest), 1).SetSize(10, 10));
            Resize(2000, dpi / 96f);

            var titleBar = Content.DrawList.TitleBar;
            var tabs = Find("Tabs").Place;

            await Assert.That(tabs.Left).IsEqualTo(Find("Menu bar").Place.Left);
            await Assert.That(titleBar.Height).IsEqualTo(tabs.Bottom);
            await Assert.That(Find("Content").Place.Top).IsEqualTo(tabs.Bottom);
        }

        [Test]
        [RunOn(OS.Windows)]
        [SupportedOSPlatform("windows10.0.19041")]
        [Arguments(96u)]
        [Arguments(105u)]
        [Arguments(108u)]
        [Arguments(120u)]
        [Arguments(144u)]
        [Arguments(156u)]
        [Arguments(192u)]
        public async Task SmallestWindowShowsAllItemsWithTheirIcons(uint dpi)
        {
            Resize(1000, dpi / 96f);
            var frame = PInvoke.GetSystemMetricsForDpi(SYSTEM_METRICS_INDEX.SM_CXFRAME, dpi);
            var width = MainWindowProcedure.GetSmallestSize(TestApp.Window.SmallestWidth, dpi).Width - frame * 2;

            Resize(width, dpi / 96f);
            TestApp.RunUntilIconsShow();

            var bar = Find("Menu bar").Place;
            var icons = Content.DrawList.Rects.ToArray().Where(static rect => rect.Texture == TextureKind.ColorGlyph).Select(static rect => rect.Place).ToArray();
            var seen = new List<string>();

            foreach (var name in MenuBarItems)
            {
                var place = Find(name).Place;
                var icon = icons.Single(icon => icon.X >= place.Left && icon.Z <= place.Right && icon.W <= place.Bottom);

                Input.MoveTo(Find(name));
                Input.Press();
                TestApp.RunFrame();
                var isPressed = Find(name).Look.State == ControlState.Pressed;
                Input.Release();
                Input.Type(SDL_Keycode.SDLK_ESCAPE);
                TestApp.RunFrame();

                seen.Add($"{icon.Z - icon.X} {icon.X - place.Left} {place.Right - icon.Z} {isPressed}");
            }

            var scale = new Scale(dpi / 96f);
            var space = scale.ToPixels(Theme.SmallSpacing);
            await Assert.That(string.Join(", ", seen.Distinct())).IsEqualTo($"{scale.ToPixels(20)} {space} {space} True");
            await Assert.That(bar.Right).IsEqualTo(Find("Discord").Place.Left);
            await Assert.That(Find("Close").Place.Right).IsEqualTo(width);
        }

        [Test]
        public async Task RowsGrowWithTheFont()
        {
            TestApp.OpenTab("a");
            var content = TestApp.App.Windows[0].BuildContent!;
            ItemText[] texts = [];

            TestApp.App.Windows[0].BuildContent = ui =>
            {
                content(ui);
                texts = [.. ui.Nodes.ToArray().OfType<ItemText>()];

                foreach (var text in texts)
                {
                    text.FontSize = 40;
                }
            };
            Resize(2000);
            Input.Click(Find("File"));
            TestApp.RunFrame();

            var item = Find("Settings").Place;
            var row = Find("Open").Place;
            var tab = Find("a").Place;

            await Assert.That(item.Height).IsGreaterThan(40);
            await Assert.That(row.Height).IsGreaterThan(40);
            await Assert.That(tab.Height).IsGreaterThan(40);
            await Assert.That(Find("Close").Place.Height).IsEqualTo(item.Height);
            await Assert.That(tab.Top).IsGreaterThan(item.Bottom);

            // Each text is whole inside of its row, with the same space above and below
            foreach (var text in texts)
            {
                var around = ((Control)text.Parent!).Place;

                await Assert.That(text.Place.Height).IsGreaterThan(40);
                await Assert.That(around.Contains(text.Place)).IsTrue();
                await Assert.That(text.Place.Top - around.Top - (around.Bottom - text.Place.Bottom)).IsBetween(-1, 1);
            }
        }

        [Test]
        public async Task ItemsOfTheMenuBarHaveTheFillOfDiscord()
        {
            var atRest = GetBoxes("Explorer").Count;

            Input.MoveTo(Find("Explorer"));
            TestApp.RunFrame();
            var hovered = GetBoxes("Explorer");
            Input.Press();
            TestApp.RunFrame();
            var pressed = GetBoxes("Explorer");
            Input.Release();

            Input.Click(Find("File"));
            Input.MoveTo(new Point(400, 400));
            TestApp.RunFrame();
            var open = GetBoxes("File");

            await Assert.That(atRest).IsEqualTo(0);
            await Assert.That(Describe(hovered)).IsEqualTo("170 0");
            await Assert.That(Describe(pressed)).IsEqualTo("128 0");
            await Assert.That(Describe(open)).IsEqualTo("170 0");

            // Gray of the light theme, and width of the line
            static string Describe(IEnumerable<DrawRect> boxes) => string.Join(", ", boxes.Select(static box => $"{box.TopLeftColor & 0xFF} {box.LineWidth}"));
        }

        [Test]
        public void RepeatedFrameAllocatesNothing()
        {
            var wide = new Size(765, 464);
            var narrow = new Size(390, 464);

            RepeatedFrame.AllocatesNothing(() =>
            {
                Content.Build(wide, 1, TimeSpan.Zero);
                TestApp.Window.OnPresented(wide, Content.DrawList.TitleBar);
                Content.Build(narrow, 1, TimeSpan.Zero);
                TestApp.Window.OnPresented(narrow, Content.DrawList.TitleBar);
            });
        }
    }
}
