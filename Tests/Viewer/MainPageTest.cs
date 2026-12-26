using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using SDL;
using Source2Viewer.Main;
using Source2Viewer.Platform;
using Source2Viewer.Shell;
using Source2Viewer.UI.Controls;
using Source2Viewer.UI.Core;
using Source2Viewer.UI.Drawing;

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

        private Control Find(string name) => Content.Describe().Single(entry => entry.Name == name).Control;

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
            Input.Type(SDL_Keycode.SDLK_RETURN);
            Input.Type(SDL_Keycode.SDLK_SPACE);
            TestApp.RunFrame();
            TestApp.RunUntil(() => Platform.OpenedUrls.Count == 2);

            await Assert.That(string.Join(' ', Platform.OpenedUrls.Distinct())).IsEqualTo("https://discord.gg/s9QQ7Wg7r4");
            await Assert.That(Platform.OpenedUrls.Count).IsEqualTo(2);
        }

        [Test]
        public async Task TabReachesOnlyDiscordAndTheLogoLeavesTheFocus()
        {
            TestApp.MainPage.BuildPage = static ui => ui.Button("Page");
            TestApp.App.UiQueue.Post(static _ => { }, null);
            TestApp.RunFrame();

            var focused = new List<string>();

            for (var i = 0; i < 3; i++)
            {
                Input.Type(SDL_Keycode.SDLK_TAB);
                TestApp.RunFrame();
                focused.Add(GetFocused());
            }

            Input.Click(Find("Page"));

            Input.Click(Find("System menu"));
            TestApp.RunFrame();
            focused.Add(GetFocused());

            await Assert.That(string.Join(' ', focused)).IsEqualTo("Discord Page Discord Page");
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

            await Assert.That(JoinNames(entries)).IsEqualTo("Title bar, System menu, Discord, Minimize, Maximize, Close");
            await Assert.That(JoinNames(pressed)).IsEqualTo("System menu, Discord");
            await Assert.That(JoinNames(focused)).IsEqualTo("Discord");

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
            await Assert.That(string.Join(' ', Platform.Calls)).IsEqualTo(opens ? nameof(IPlatform.OpenSystemMenu) : "");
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
        [Arguments(1f, 32, 16)]
        [Arguments(1.5f, 48, 24)]
        [Arguments(2f, 64, 32)]
        public async Task IconsHaveTheSizeOfTheScale(float scale, int logo, int discord)
        {
            TestApp.Window.RequestFrame(new Size(1000, 600), scale);
            TestApp.RunFrame();
            TestApp.RunUntilIconsShow();

            var logoPlace = Find("System menu").Place;
            var discordPlace = Find("Discord").Place;
            var icons = Content.DrawList.Rects.ToArray();
            var logoIcon = icons.Single(static rect => rect.Texture == TextureKind.ColorGlyph).Place;

            // The other image in the atlas of one color is the cross of the close button
            var discordIcon = icons.First(static rect => rect.Texture == TextureKind.Glyph).Place;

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
            TestApp.RunFrame();
            var focused = GetBoxes("Discord");
            var place = Find("Discord").Place;

            await Assert.That(before).IsEmpty();
            await Assert.That(focused.Count).IsEqualTo(1);
            await Assert.That(focused[0].LineWidth).IsEqualTo(1);
            await Assert.That(focused[0].Place).IsEqualTo(new Vector4(place.Left, place.Top, place.Right, place.Bottom));
        }

        // All tests share the theme
        [Test]
        [NotInParallel]
        public async Task DiscordHasTheColorOfTheTheme()
        {
            var light = GetColor();
            Theme.Current = Theme.Dark;
            var dark = GetColor();
            Theme.Current = Theme.Light;

            await Assert.That(light).IsEqualTo(0xFF000000);
            await Assert.That(dark).IsEqualTo(0xFFFFFFFF);

            uint GetColor()
            {
                TestApp.App.UiQueue.Post(static _ => { }, null);
                TestApp.RunFrame();
                TestApp.RunUntilIconsShow();
                return Content.DrawList.Rects.ToArray().First(static rect => rect.Texture == TextureKind.Glyph).TopLeftColor;
            }
        }

        [Test]
        public void RepeatedFrameAllocatesNothing()
        {
            var wide = new Size(765, 464);
            var narrow = new Size(400, 464);

            RepeatedFrame.AllocatesNothing(() =>
            {
                Content.Build(wide, 1, TimeSpan.Zero);
                Content.Build(narrow, 1, TimeSpan.Zero);
            });
        }
    }
}
