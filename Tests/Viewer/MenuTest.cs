using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using SDL;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.App.Shell;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace Tests.Viewer
{
    /// <summary>Tests of a menu bar with two menus and a button, above a page with a field and a button.</summary>
    public sealed class MenuTest : IDisposable
    {
        private static readonly Icon Icon = AppIcons.Icons["Open"];

        private readonly TestPlatform Platform = new();
        private readonly TestApp TestApp;
        private readonly List<string> Results = [];
        private readonly List<Tab> Tabs = [];
        private string Text = "text";
        private bool HasMenu = true;
        private bool HasMixedMenu;
        private Icon? AboutIcon = Icon;

        /// <summary>Text of the item without an icon in the mixed menu.</summary>
        private string PlainText = string.Empty;

        /// <summary>Builder of the window, set in each build.</summary>
        private Ui? Ui;

        private TestInput Input => TestApp.Input;

        private UiWindow Content => TestApp.App.Windows[0].Content;

        /// <summary>Names of the items in the open menu.</summary>
        private string OpenItems => string.Join(' ', Content.Describe().Where(static entry => entry.Control is { IsInPopup: true, Role: Role.MenuItem }).Select(static entry => entry.Name));

        public MenuTest()
        {
            TestApp = new TestApp(Platform, new Size(800, 600));
            TestApp.App.Windows[0].BuildContent = Build;
            TestApp.RunFrame();
            TestApp.RunUntilIconsShow();
        }

        public void Dispose() => TestApp.Dispose();

        private void Build(Ui ui)
        {
            Ui = ui;

            using (ui.TitleBar())
            using (ui.Column())
            {
                using (ui.TitleRow())
                {
                    if (HasMenu)
                    {
                        BuildMenuBar(ui);
                    }
                }

                ui.TabBar("Tabs", Tabs, null);
            }

            using (ui.Row())
            {
                ui.TextField("Field", ref Text);

                // Beside the menu
                if (ui.Button("Page"))
                {
                    Results.Add("Page");
                }
            }

            if (ui.Shortcut(new(Key.W, Ctrl: true)))
            {
                Results.Add("Shortcut");
            }
        }

        private void BuildMenuBar(Ui ui)
        {
            using (ui.MenuBar("Menu bar"))
            {
                using (ui.Menu("File", Icon))
                {
                    AddResult(ui.MenuItem("Open", Icon, new(Key.O, Ctrl: true)), "Open");
                    AddResult(ui.MenuItem("Save", Icon, new(Key.S, Ctrl: true, Shift: true)), "Save");
                }

                AddResult(ui.MenuItem("About", AboutIcon), "About");

                using (ui.Menu("Edit", Icon))
                {
                    AddResult(ui.MenuItem("Copy", Icon), "Copy");
                }

                if (HasMixedMenu)
                {
                    using (ui.Menu("Mixed", Icon))
                    {
                        ui.MenuItem("With an icon", Icon);
                        ui.MenuItem(PlainText, shortcut: new(Key.M, Ctrl: true));
                    }
                }
            }
        }

        /// <summary>Notes a chosen item, the control with the focus and whether a menu is open at that time.</summary>
        private void AddResult(bool isChosen, string name)
        {
            if (isChosen)
            {
                Results.Add($"{name} {GetFocused()} {(Ui!.Layers.Opener == null ? "closed" : "open")}");
            }
        }

        private void RemoveMenuBar()
        {
            HasMenu = false;
            Content.SetOutdated();
            TestApp.RunFrame();
        }

        private void RemoveIconOfAbout()
        {
            AboutIcon = null;
            Content.SetOutdated();
            TestApp.RunFrame();
        }

        /// <summary>Adds a menu to the bar, with an item that has an icon and one without.</summary>
        /// <param name="plainText">Text of the item without an icon.</param>
        private void ShowMixedMenu(string plainText = "Without")
        {
            HasMixedMenu = true;
            PlainText = plainText;
            Content.SetOutdated();
            TestApp.RunFrame();
        }

        private string GetFocused() => Ui!.Focus.Control?.Name ?? "None";

        private Control Find(string name) => Content.Describe().Single(entry => entry.Name == name && entry.Role != Role.Menu).Control;

        private void MoveTo(string name)
        {
            Input.MoveTo(Find(name));
            TestApp.RunFrame();
        }

        private void Click(string name)
        {
            Input.Click(Find(name));
            TestApp.RunFrame();
        }

        private void Press(string name)
        {
            Input.MoveTo(Find(name));
            Input.Press();
            TestApp.RunFrame();
        }

        private void Release()
        {
            Input.Release();
            TestApp.RunFrame();
        }

        [Test]
        public async Task PressOpensAndTheNextOneCloses()
        {
            Press("File");
            var pressed = OpenItems;
            Release();
            var released = OpenItems;

            Press("File");
            var pressedAgain = OpenItems;
            Release();
            Input.MoveTo(Find("About"));
            TestApp.RunFrame();
            MoveTo("File");

            await Assert.That(pressed).IsEqualTo("Open Save");
            await Assert.That(released).IsEqualTo("Open Save");
            await Assert.That(pressedAgain).IsEmpty();
            await Assert.That(OpenItems).IsEmpty();
            await Assert.That(Results).IsEmpty();
        }

        [Test]
        public async Task ItemRunsAfterTheMenuClosedAndTheFocusIsBack()
        {
            Click("Field");
            Click("File");
            var opened = GetFocused();
            var caret = Platform.CaretPlace;

            Click("Save");
            Click("File");
            Click("Open");

            await Assert.That(opened).IsEqualTo("File");
            await Assert.That(caret).IsNull();
            await Assert.That(string.Join(", ", Results)).IsEqualTo("Save Field closed, Open Field closed");
            await Assert.That(GetFocused()).IsEqualTo("Field");
            await Assert.That(Platform.CaretPlace).IsNotNull();
            await Assert.That(OpenItems).IsEmpty();
        }

        [Test]
        public async Task PressCanBeDraggedToAnItem()
        {
            Press("File");
            MoveTo("Open");
            var dragged = Find("Open").Look.State;
            MoveTo("Save");
            Release();

            await Assert.That(dragged).IsEqualTo(ControlState.Hovered);
            await Assert.That(string.Join(", ", Results)).IsEqualTo("Save None closed");
        }

        [Test]
        public async Task PressDraggedElsewhereChoosesNothing()
        {
            Press("File");
            MoveTo("Page");
            Release();
            var afterPage = OpenItems;

            // The menu follows the pointer to another title, which takes only a press of its own
            Press("File");
            Release();
            Press("File");
            MoveTo("About");
            Release();

            await Assert.That(afterPage).IsEqualTo("Open Save");
            await Assert.That(OpenItems).IsEmpty();
            await Assert.That(Results).IsEmpty();
        }

        [Test]
        [Arguments("About")]
        [Arguments("Edit")]
        public async Task WheelOverTheBarKeepsTheMenu(string rested)
        {
            MoveTo(rested);
            Input.Type(SDL_Keycode.SDLK_F10);
            Input.Type(SDL_Keycode.SDLK_DOWN);
            TestApp.RunFrame();
            Input.TurnWheel(-1);
            TestApp.RunFrame();

            await Assert.That(Ui!.Layers.Opener?.Name).IsEqualTo("File");
            await Assert.That(Ui.Layers.Chosen?.Name).IsEqualTo("Open");
            await Assert.That(OpenItems).IsEqualTo("Open Save");
        }

        [Test]
        public async Task OpenMenuFollowsThePointerAlongTheBar()
        {
            Click("Field");
            Click("File");
            MoveTo("About");
            var overButton = (OpenItems, GetFocused());
            MoveTo("Edit");
            var overOther = (OpenItems, GetFocused());
            MoveTo("File");
            var back = (OpenItems, GetFocused());

            await Assert.That(overButton).IsEqualTo(("", "Field"));
            await Assert.That(overOther).IsEqualTo(("Copy", "Edit"));
            await Assert.That(back).IsEqualTo(("Open Save", "File"));
        }

        [Test]
        [Arguments("leave")]
        [Arguments("click")]
        [Arguments("key")]
        public async Task MenuDoesNotOpenByItselfLater(string between)
        {
            Click("File");
            MoveTo("About");

            switch (between)
            {
                case "leave":
                    MoveTo("Page");
                    break;

                case "click":
                    Click("About");
                    break;

                case "key":
                    Input.Type(SDL_Keycode.SDLK_ESCAPE);
                    break;
            }

            MoveTo("File");

            await Assert.That(OpenItems).IsEmpty();
        }

        [Test]
        [Arguments(SDLButton.SDL_BUTTON_LEFT)]
        [Arguments(SDLButton.SDL_BUTTON_RIGHT)]
        public async Task ClickOutsideOnlyCloses(SDLButton button)
        {
            Click("Field");
            Click("File");
            var isCovered = Content.Describe().Single(static entry => entry.Name == "Page").IsCovered;

            MoveTo("Page");
            var state = Find("Page").Look.State;
            Input.Press(button);
            Input.Release(button);
            TestApp.RunFrame();
            var closed = (OpenItems, GetFocused(), Results.Count);

            Click("Page");

            await Assert.That(isCovered).IsTrue();
            await Assert.That(state).IsEqualTo(ControlState.Normal);
            await Assert.That(closed).IsEqualTo(("", "Field", 0));
            await Assert.That(string.Join(", ", Results)).IsEqualTo("Page");
        }

        [Test]
        public async Task ButtonOfTheBarActsOnReleaseOverTheSameItem()
        {
            Press("About");
            var pressed = (Results.Count, Find("About").Look.State);
            MoveTo("Page");
            Release();
            var moved = Results.Count;

            Click("Field");
            Click("File");
            Click("About");

            await Assert.That(pressed).IsEqualTo((0, ControlState.Pressed));
            await Assert.That(moved).IsEqualTo(0);
            await Assert.That(string.Join(", ", Results)).IsEqualTo("About Field closed");
        }

        [Test]
        public async Task KeysOfAnOpenMenuDontReachTheFieldBehind()
        {
            Click("Field");
            Input.Type(SDL_Keycode.SDLK_END);
            Click("File");
            Input.TypeText("x");
            Input.Type(SDL_Keycode.SDLK_BACKSPACE);
            Input.Type(SDL_Keycode.SDLK_SPACE);
            TestApp.RunFrame();
            var open = OpenItems;

            // Close the menu, and leave the bar
            Input.Type(SDL_Keycode.SDLK_ESCAPE);
            Input.Type(SDL_Keycode.SDLK_ESCAPE);
            Input.TypeText("y");
            TestApp.RunFrame();

            await Assert.That(open).IsEqualTo("Open Save");
            await Assert.That(OpenItems).IsEmpty();
            await Assert.That(Text).IsEqualTo("texty");
        }

        [Test]
        public async Task ShortcutsWorkWithAndWithoutTheMenu()
        {
            Click("Field");
            Input.PressKey(SDL_Keycode.SDLK_O, SDL_Keymod.SDL_KMOD_LCTRL);
            Input.PressKey(SDL_Keycode.SDLK_O, SDL_Keymod.SDL_KMOD_LCTRL, isRepeat: true);
            Input.Type(SDL_Keycode.SDLK_O, SDL_Keymod.SDL_KMOD_LCTRL | SDL_Keymod.SDL_KMOD_LSHIFT);
            TestApp.RunFrame();

            Click("File");
            Input.Type(SDL_Keycode.SDLK_O, SDL_Keymod.SDL_KMOD_LCTRL);
            TestApp.RunFrame();
            var closed = OpenItems;

            Click("File");
            Input.Type(SDL_Keycode.SDLK_W, SDL_Keymod.SDL_KMOD_LCTRL);
            TestApp.RunFrame();

            await Assert.That(closed).IsEmpty();
            await Assert.That(OpenItems).IsEmpty();
            await Assert.That(string.Join(", ", Results)).IsEqualTo("Open Field closed, Open Field closed, Shortcut");
        }

        [Test]
        public async Task MenuClosesWithTheFocusOfTheWindow()
        {
            Click("Field");
            Click("File");
            Input.Send(SDL_EventType.SDL_EVENT_WINDOW_FOCUS_LOST);
            TestApp.RunFrame();

            await Assert.That(OpenItems).IsEmpty();
            await Assert.That(GetFocused()).IsEqualTo("Field");
        }

        [Test]
        public async Task MenuClosesWithItsTitle()
        {
            Click("Field");
            Click("File");
            RemoveMenuBar();

            await Assert.That(Ui!.Layers.Opener).IsNull();
            await Assert.That(GetFocused()).IsEqualTo("Field");
        }

        [Test]
        public async Task MenuLiesBelowItsTitleAndAboveEverything()
        {
            Click("File");

            var title = Find("File").Place;
            var menu = Content.Describe().Single(static entry => entry.Role == Role.Menu).Control;
            var open = Find("Open").Place;
            var rects = Content.DrawList.Rects.ToArray();
            var shadow = Array.FindIndex(rects, static rect => rect.FadeWidth > 0);
            var background = rects[shadow + 1];

            await Assert.That(menu.Place.Location).IsEqualTo(new Point(title.Left, title.Bottom));
            await Assert.That(open.Bottom).IsEqualTo(Find("Save").Place.Top);
            await Assert.That(menu.Place.Bottom - Find("Save").Place.Bottom).IsEqualTo(open.Top - menu.Place.Top);
            await Assert.That(menu.Clip).IsEqualTo(new Rectangle(0, 0, 800, 600));
            await Assert.That(open.Width).IsEqualTo(Find("Save").Place.Width);
            await Assert.That(background.Place).IsEqualTo(new Vector4(menu.Place.Left, menu.Place.Top, menu.Place.Right, menu.Place.Bottom));
            await Assert.That(background.Radii).IsEqualTo(new Vector4(8));

            // The shadow darkens neither the menu nor the title, and everything above the shadow belongs to both
            var fill = Array.FindLastIndex(rects, rect => rect.Place == new Vector4(title.Left, title.Top, title.Right, title.Bottom));
            await Assert.That(fill).IsGreaterThan(shadow);
            await Assert.That(rects[(shadow + 1)..].All(rect => rect.Place.X >= menu.Place.Left && rect.Place.Y >= title.Top && rect.Place.W <= menu.Place.Bottom)).IsTrue();
        }

        [Test]
        [Arguments(1f, 10)]
        [Arguments(1.5f, 15)]
        public async Task ShortcutsAreGrayAndEndAtTheSamePlace(float scale, int space)
        {
            TestApp.Window.RequestFrame(new Size(1200, 900), scale);
            TestApp.RunFrame();
            Click("File");
            MoveTo("Open");

            var menu = Content.Describe().Single(static entry => entry.Role == Role.Menu).Control.Place;
            var (hoveredRight, hoveredColor) = GetLastLetter("Open");
            var (right, color) = GetLastLetter("Save");

            // The letters end a little before their width does
            await Assert.That(menu.Right - space - hoveredRight).IsBetween(0, 2);
            await Assert.That(menu.Right - space - right).IsBetween(0, 2);
            await Assert.That(hoveredColor).IsEqualTo(Theme.Current.Contrast.ToArgb());
            await Assert.That(color).IsEqualTo(Theme.Current.ContrastSoft.ToArgb());

            (float Right, int Color) GetLastLetter(string item)
            {
                var place = Find(item).Place;
                var letter = Content.DrawList.Rects.ToArray()
                    .Where(rect => rect.Texture == TextureKind.Glyph && rect.Place.Z <= place.Right && rect.Place.Y >= place.Top && rect.Place.W <= place.Bottom)
                    .MaxBy(static rect => rect.Place.Z);
                var bytes = letter.TopLeftColor;

                return (letter.Place.Z, Color.FromArgb((int)(bytes & 0xFF), (int)(bytes >> 8 & 0xFF), (int)(bytes >> 16 & 0xFF)).ToArgb());
            }
        }

        [Test]
        [Arguments(1f)]
        [Arguments(1.25f)]
        [Arguments(1.5f)]
        [Arguments(2f)]
        public async Task RowsWithAndWithoutIconsAreAligned(float scale)
        {
            ShowMixedMenu();
            TestApp.Window.RequestFrame(new Size(1600, 900), scale);
            TestApp.RunFrame();
            Click("Mixed");

            var with = Find("With an icon").Place;
            var without = Find("Without").Place;
            var icon = Content.DrawList.Rects.ToArray().Single(rect => rect.Texture == TextureKind.ColorGlyph && IsInside(rect, with));

            // Neither text is cut
            await Assert.That(CountLetters(with)).IsEqualTo("Withanicon".Length);
            await Assert.That(CountLetters(without)).IsEqualTo("WithoutCtrl+M".Length);
            await Assert.That(without.Height).IsEqualTo(with.Height);
            await Assert.That(GetFirstLetter(without) - GetFirstLetter(with)).IsBetween(-1, 1);
            await Assert.That(GetFirstLetter(with)).IsGreaterThan(icon.Place.Z);
            await Assert.That(icon.Place.Y - with.Top).IsEqualTo(with.Bottom - icon.Place.W);

            int CountLetters(Rectangle row) => Content.DrawList.Rects.ToArray().Count(rect => rect.Texture == TextureKind.Glyph && IsInside(rect, row));

            float GetFirstLetter(Rectangle row)
                => Content.DrawList.Rects.ToArray().Where(rect => rect.Texture == TextureKind.Glyph && IsInside(rect, row)).Min(static rect => rect.Place.X);

            static bool IsInside(DrawRect rect, Rectangle row)
                => rect.Place.X >= row.Left && rect.Place.Z <= row.Right && rect.Place.Y >= row.Top && rect.Place.W <= row.Bottom;
        }

        [Test]
        public async Task LongTextIsCutBeforeTheShortcut()
        {
            ShowMixedMenu();
            Click("Mixed");
            var usualWidth = GetTexts()[1].Width;

            ShowMixedMenu(string.Join(' ', Enumerable.Repeat("long", 40)));
            TestApp.Window.RequestFrame(new Size(300, 600), 1);
            TestApp.RunFrame();
            var menu = Content.Describe().Single(static entry => entry.Role == Role.Menu).Bounds;
            var row = Find(PlainText).Place;
            var texts = GetTexts();

            await Assert.That((menu.Left, menu.Right)).IsEqualTo((0, 300));
            await Assert.That(texts[1].Width).IsEqualTo(usualWidth);
            await Assert.That(row.Right - texts[1].Right).IsEqualTo(Theme.Spacing);
            await Assert.That(texts[0].Right).IsLessThanOrEqualTo(texts[1].Left - Theme.Spacing);
            await Assert.That(texts[0].Width).IsGreaterThan(100);

            // Text and shortcut
            Rectangle[] GetTexts() => [.. Ui!.Nodes.ToArray().OfType<ItemText>().Where(text => text.Parent == Find(PlainText)).Select(static text => text.Place)];
        }

        [Test]
        [Arguments(SDLButton.SDL_BUTTON_RIGHT)]
        [Arguments(SDLButton.SDL_BUTTON_MIDDLE)]
        public async Task ItemStaysHighlightedWhileAnotherButtonIsHeld(SDLButton button)
        {
            Click("File");
            MoveTo("Open");
            var place = Find("Open").Place;
            Input.Press(button);
            Input.MoveTo(place.Location + new Size(5, 5));
            TestApp.RunFrame();
            var held = Find("Open").IsChosenItem;
            Input.Release(button);
            TestApp.RunFrame();

            await Assert.That(held).IsTrue();
            await Assert.That(OpenItems).IsEqualTo("Open Save");
            await Assert.That(Results).IsEmpty();
        }

        [Test]
        public async Task SmallestWidthFollowsTheIconsOfTheBar()
        {
            var before = Content.DrawList.TitleBar.SmallestWidth;
            var iconWidth = Ui!.Nodes.ToArray().OfType<ItemIcon>().Single(icon => icon.Parent == Find("About")).Place.Width;
            RemoveIconOfAbout();

            await Assert.That(before - Content.DrawList.TitleBar.SmallestWidth).IsEqualTo(iconWidth);
        }

        [Test]
        public async Task SmallestWidthFollowsTheItemsOfTheBar()
        {
            var before = Content.DrawList.TitleBar.SmallestWidth;
            ShowMixedMenu();
            var after = Content.DrawList.TitleBar.SmallestWidth;

            TestApp.Window.RequestFrame(new Size((int)after, 600), 1);
            TestApp.RunFrame();
            var item = Find("Mixed").Place;

            await Assert.That(after - before).IsEqualTo(item.Width);
            await Assert.That(item.Right).IsEqualTo((int)after);
        }

        [Test]
        public async Task ItemTakesTheMouseInsideOfTheTitleBar()
        {
            Click("File");
            var top = Find("Open").Place.Location + new Size(20, 0);
            Input.MoveTo(top);
            TestApp.RunFrame();
            var hovered = Find("Open").Look.State;
            Input.Press();
            Input.Release();
            TestApp.RunFrame();
            var clicked = string.Join(", ", Results);

            Press("File");
            Input.MoveTo(top);
            Input.Release();
            TestApp.RunFrame();

            await Assert.That(top.Y).IsLessThan(Content.DrawList.TitleBar.Height);
            await Assert.That(hovered).IsEqualTo(ControlState.Hovered);
            await Assert.That(clicked).IsEqualTo("Open None closed");
            await Assert.That(string.Join(", ", Results)).IsEqualTo("Open None closed, Open None closed");
        }

        [Test]
        public async Task IconsOfAClosedMenuAreReady()
        {
            Click("File");

            await Assert.That(Content.LacksIcons).IsFalse();

            TestApp.Window.RequestFrame(new Size(1600, 1200), 2);
            Input.Type(SDL_Keycode.SDLK_ESCAPE);
            TestApp.RunFrame();
            TestApp.RunUntilIconsShow();
            Click("File");

            await Assert.That(OpenItems).IsEqualTo("Open Save");
            await Assert.That(Content.LacksIcons).IsFalse();
        }

        [Test]
        public async Task BlockedWindowTakesNoInput()
        {
            Click("Field");
            Input.MoveTo(Find("Page"));
            Input.Press();
            TestApp.RunFrame();

            Content.IsBlocked = true;
            Input.Release();
            Click("Page");
            Input.TypeText("x");
            Input.Type(SDL_Keycode.SDLK_W, SDL_Keymod.SDL_KMOD_LCTRL);
            TestApp.RunFrame();
            var blocked = (Results.Count, Text);

            Content.IsBlocked = false;
            Click("Page");

            await Assert.That(blocked).IsEqualTo((0, "text"));
            await Assert.That(string.Join(", ", Results)).IsEqualTo("Page");
        }

        [Test]
        public void RepeatedFrameWithAnOpenMenuAllocatesNothing()
        {
            Click("File");

            RepeatedFrame.AllocatesNothing(() =>
            {
                Content.Build(new Size(800, 600), 1, TimeSpan.Zero);
                Content.Build(new Size(400, 600), 1, TimeSpan.Zero);
            });
        }
    }
}
