using System.Drawing;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using SDL;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace Tests.Viewer
{
    public sealed class LayoutInspectorTest : IDisposable
    {
        private static readonly Size WindowSize = new(800, 600);

        private readonly TestPlatform Platform = new();
        private readonly TestApp TestApp;
        private Action<Ui> BuildPage;
        private string Text = string.Empty;

        /// <summary>Line that built the last box of <see cref="BuildColumn"/>.</summary>
        private int BoxLine;

        private TestInput Input => TestApp.Input;

        private UiWindow Content => TestApp.App.Windows[0].Content;

        public LayoutInspectorTest()
        {
            BuildPage = BuildColumn;
            TestApp = new TestApp(Platform, WindowSize);
            TestApp.App.Windows[0].BuildContent = ui => BuildPage(ui);
            TestApp.RunFrame();
        }

        public void Dispose() => TestApp.Dispose();

        /// <summary>Column at 0,0 with a field, a box, and an empty row that is 20 high.</summary>
        private void BuildColumn(Ui ui)
        {
            using (ui.Column(hasSpacing: true))
            {
                ui.TextField("Field", ref Text);
                AddBox(ui, "Box", 100, 40);
                BoxLine = GetLine() - 1;
                ui.OpenContainer(new LayoutStyle { Arrangement = Arrangement.Row, Width = Sizing.Fixed(60), Height = Sizing.Fixed(20) }, "Page.cs", 7).Dispose();
            }
        }

        private static void AddBox(Ui ui, string name, int width, int height, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
            => ui.Add<TestBox>(Role.Viewport, name, file, line).SetSize(width, height);

        private static int GetLine([CallerLineNumber] int line = 0) => line;

        private void Show(Action<Ui> build)
        {
            BuildPage = build;
            Content.SetOutdated();
            TestApp.RunFrame();
        }

        private void MoveTo(Point point)
        {
            Input.MoveTo(point);
            TestApp.RunFrame();
        }

        private void Type(SDL_Keycode key, SDL_Keymod modifiers = SDL_Keymod.SDL_KMOD_NONE)
        {
            Input.Type(key, modifiers);
            TestApp.RunFrame();
        }

        private Control Find(string name) => Content.Describe().Single(entry => entry.Name == name && entry.Role != Role.Menu).Control;

#if DEBUG
        /// <summary>Overlay that F12 has added to the painted frame.</summary>
        /// <param name="Outlines">Places and colors, from the window to the box under the pointer.</param>
        /// <param name="Label">Place of the label.</param>
        /// <param name="GlyphCount">Number of glyphs in the label, without white space.</param>
        private sealed record Overlay(List<(Rectangle Place, Color Color)> Outlines, Rectangle Label, int GlyphCount);

        /// <summary>Shows the overlay for one frame.</summary>
        private Overlay GetOverlay()
        {
            var count = Content.DrawList.Rects.Length;
            Type(SDL_Keycode.SDLK_F12);
            var overlay = ReadOverlay(count);
            Type(SDL_Keycode.SDLK_F12);
            return overlay;
        }

        /// <summary>Reads the overlay, which adds its rectangles at the end of the draw list.</summary>
        /// <param name="contentCount">Number of rectangles without the overlay.</param>
        private Overlay ReadOverlay(int contentCount)
        {
            var rects = Content.DrawList.Rects[contentCount..].ToArray();

            // The label begins with a shadow and a fill
            var shadow = Array.FindIndex(rects, static rect => rect.LineWidth == 0);
            var outlines = rects[..shadow].Select(static rect => (ToRectangle(rect.Place), ToColor(rect.TopLeftColor)));
            var glyphCount = rects.Count(static rect => rect.Texture == TextureKind.Glyph);

            return new Overlay([.. outlines], ToRectangle(rects[shadow + 1].Place), glyphCount);
        }

        private static Rectangle ToRectangle(Vector4 edges) => Rectangle.FromLTRB((int)edges.X, (int)edges.Y, (int)edges.Z, (int)edges.W);

        private static Color ToColor(uint color) => Color.FromArgb((int)(color >> 24), (int)(color & 0xFF), (int)(color >> 8 & 0xFF), (int)(color >> 16 & 0xFF));

        /// <summary>Joins the kinds of the box at a point and of those around.</summary>
        private string GetKinds(Point point)
        {
            var layout = Content.InspectLayout(point)!;
            return string.Join(' ', layout.Around.Prepend(layout.Box).Select(static box => box.Kind));
        }

        [Test]
        public async Task OutlinesTheControlAndTheBoxesAround()
        {
            var place = Find("Box").Place;
            Input.Click(Find("Field"));
            MoveTo(place.Location);

            var overlay = GetOverlay();
            var column = Content.InspectLayout(place.Location)!.Around[0].Place;

            await Assert.That(GetKinds(place.Location)).IsEqualTo("viewport column window");
            await Assert.That(overlay.Outlines.Select(static outline => outline.Place)).IsEquivalentTo([new Rectangle(Point.Empty, WindowSize), column, place]);
            await Assert.That(overlay.Outlines[^1].Color.ToArgb()).IsEqualTo(Theme.Current.Accent.ToArgb());
            await Assert.That(overlay.Outlines[1].Color.A).IsLessThan((byte)128);
            await Assert.That(overlay.Label.IntersectsWith(place)).IsFalse();
        }

        [Test]
        public async Task LabelDescribesAControl()
        {
            TestApp.Window.RequestFrame(WindowSize, 1.5f);
            TestApp.RunFrame();
            var place = Find("Box").Place;

            await Assert.That(Content.InspectLayout(place.Location)!.Box.ToString()).IsEqualTo($"""
                viewport "Box"
                Place: 12, {place.Y}
                Size: 100 x 40
                At 100%: 8, {MathF.Round(place.Y / 1.5f, 1)}, 66.7 x 26.7
                Smallest: 100 x 40
                Largest: 100 x 40
                Padding: left 0, top 0, right 0, bottom 0
                Gap: 0
                Tests/Viewer/LayoutInspectorTest.cs:{BoxLine}
                """.ReplaceLineEndings("\n"));
        }

        [Test]
        public async Task LabelFollowsThePointer()
        {
            var place = Find("Box").Place;

            // Neither the page nor the overlay changes the number of rectangles of the content
            Input.Click(Find("Field"));
            MoveTo(place.Location);
            var contentCount = Content.DrawList.Rects.Length;
            Type(SDL_Keycode.SDLK_F12);

            foreach (var pointer in new[] { place.Location, new Point(1, 1), new Point(400, 500), place.Location })
            {
                MoveTo(pointer);
                var overlay = ReadOverlay(contentCount);
                var text = Content.InspectLayout(pointer)!.Box.ToString();

                await Assert.That(overlay.GlyphCount).IsEqualTo(text.Count(static character => !char.IsWhiteSpace(character)));
            }
        }

        [Test]
        public async Task EmptyRowAndColumnAreBoxes()
        {
            var inRow = Find("Box").Place.Location + new Size(5, 40 + Theme.Spacing + 5);
            MoveTo(inRow);
            var overlay = GetOverlay();
            var row = Content.InspectLayout(inRow)!;
            var column = Content.InspectLayout(new Point(1, 1))!;

            await Assert.That(overlay.Outlines[^1].Place).IsEqualTo(new Rectangle(8, inRow.Y - 5, 60, 20));
            await Assert.That(row.Box.ToString()).StartsWith("row\n");
            await Assert.That(row.Box.ToString()).EndsWith("\nPage.cs:7");
            await Assert.That(column.Box.ToString()).Contains("\nPadding: left 8, top 8, right 8, bottom 8\nGap: 8\n");
            await Assert.That(string.Join(' ', column.Children.Select(static box => box.Kind))).IsEqualTo("textbox viewport row");
        }

        [Test]
        public async Task HiddenPartsOfANarrowRowAreNoBoxes()
        {
            Show(static ui =>
            {
                using (ui.OpenContainer(new LayoutStyle { Padding = new Edges(20) }, "Page.cs", 1))
                using (ui.OpenContainer(new LayoutStyle { Arrangement = Arrangement.Row, Width = Sizing.Fixed(60) }, "Page.cs", 2))
                {
                    AddBox(ui, "Shown", 40, 20);
                    ui.Add<TestBox>(Role.Viewport, "Hidden", "Page.cs", 3, new LayoutStyle { HideOrder = 1 }).SetSize(40, 20);
                }
            });

            var row = Content.InspectLayout(new Point(65, 25))!;

            await Assert.That(row.Box.Kind).IsEqualTo("row");
            await Assert.That(row.Children.Single().Name).IsEqualTo("Shown");
            await Assert.That(row.Children.Single().ReachesOutOfParent).IsFalse();
        }

        [Test]
        public async Task LiesAboveAnOpenMenu()
        {
            var icon = AppIcons.Icons["Open"];

            Show(ui =>
            {
                using (ui.TitleBar())
                using (ui.TitleRow())
                using (ui.MenuBar("Menu bar"))
                using (ui.Menu("File", icon))
                {
                    ui.MenuItem("Open", icon);
                }

                BuildColumn(ui);
            });
            TestApp.RunUntilIconsShow();
            Input.Click(Find("File"));
            TestApp.RunFrame();
            var item = Find("Open").Place;
            MoveTo(item.Location + item.Size / 2);

            var overlay = GetOverlay();

            await Assert.That(GetKinds(item.Location)).IsEqualTo("menuitem menu window");
            await Assert.That(overlay.Outlines[^1].Place).IsEqualTo(item);
            await Assert.That(overlay.Outlines.Count).IsEqualTo(3);

            // The key has not closed the menu
            await Assert.That(Find("Open").Place).IsEqualTo(item);
        }

        [Test]
        [Arguments(1f)]
        [Arguments(1.5f)]
        public async Task LabelStaysInTheWindowAndBesideTheBox(float scale)
        {
            var size = new Size((int)(WindowSize.Width * scale), (int)(WindowSize.Height * scale));
            var window = new Rectangle(Point.Empty, size);
            TestApp.Window.RequestFrame(size, scale);

            // At 100% scale
            Point[] corners = [new(0, 0), new(700, 0), new(0, 560), new(700, 560), new(350, 280)];

            foreach (var corner in corners)
            {
                Show(ui =>
                {
                    using (ui.OpenContainer(new LayoutStyle { Padding = new Edges(corner.X, corner.Y, 0, 0) }, "Page.cs", 1))
                    {
                        AddBox(ui, "Placed", ui.Scale.ToPixels(100), ui.Scale.ToPixels(40));
                    }
                });

                var place = Find("Placed").Place;

                foreach (var pointer in new[] { place.Location, new Point(place.Right - 1, place.Bottom - 1) })
                {
                    MoveTo(pointer);
                    var overlay = GetOverlay();

                    await Assert.That(overlay.Outlines[^1].Place).IsEqualTo(place);
                    await Assert.That(window.Contains(overlay.Label)).IsTrue();
                    await Assert.That(overlay.Label.IntersectsWith(place)).IsFalse();
                }
            }
        }

        [Test]
        public async Task LabelOfTheWholeWindowIsBesideThePointer()
        {
            var window = new Rectangle(Point.Empty, WindowSize);
            Show(static _ => { });

            foreach (var pointer in new[] { new Point(0, 0), new Point(799, 599), new Point(400, 300) })
            {
                MoveTo(pointer);
                var overlay = GetOverlay();

                await Assert.That(overlay.Outlines.Single().Place).IsEqualTo(window);
                await Assert.That(window.Contains(overlay.Label)).IsTrue();
                await Assert.That(overlay.Label.Contains(pointer)).IsFalse();
            }
        }

        /// <summary>Moves over a box that fills the smallest window and has the longest label.</summary>
        [Test]
        [Arguments(1f, 398, 372)]
        [Arguments(1.5f, 597, 558)]
        public async Task LabelInASmallWindowIsBesideTheArrow(float scale, int width, int height)
        {
            var size = new Size(width, height);
            var window = new Rectangle(Point.Empty, size);
            var arrowSize = (int)(20 * scale);
            TestApp.Window.RequestFrame(size, scale);
            Show(static ui =>
            {
                using (ui.OpenContainer(new LayoutStyle { Width = Sizing.Fixed(390), Height = Sizing.Fixed(364), IgnoresContent = true }, "Page.cs", 1))
                {
                    AddBox(ui, "Large", 900, 900);
                }
            });

            var covering = new List<Point>();
            var outside = new List<Point>();

            for (var y = height / 3; y < height * 2 / 3; y++)
            {
                var pointer = new Point(width / 4, y);
                MoveTo(pointer);
                var label = GetOverlay().Label;

                if (label.IntersectsWith(new Rectangle(pointer, new Size(arrowSize, arrowSize))))
                {
                    covering.Add(pointer);
                }

                if (!window.Contains(label))
                {
                    outside.Add(pointer);
                }
            }

            var text = Content.InspectLayout(new Point(width / 2, height / 2))!.Box.ToString();

            await Assert.That(text).Contains("\nReaches out of the window\nReaches out of the box around it\nClipped\n");
            await Assert.That(covering).IsEmpty();
            await Assert.That(outside).IsEmpty();
        }

        [Test]
        public async Task MarksWhatReachesOut()
        {
            Show(static ui =>
            {
                using (ui.OpenContainer(new LayoutStyle { Arrangement = Arrangement.Row, Width = Sizing.Fixed(200) }, "Page.cs", 1))
                {
                    AddBox(ui, "Wide", 900, 40);
                }

                using (ui.OpenContainer(new LayoutStyle { Width = Sizing.Fixed(50), Height = Sizing.Fixed(20), IgnoresContent = true }, "Page.cs", 2))
                {
                    AddBox(ui, "Cut", 80, 10);
                }

                using (ui.OpenContainer(new LayoutStyle { Arrangement = Arrangement.Row, Width = Sizing.Grow, Height = Sizing.Fixed(20), IgnoresContent = true }, "Page.cs", 3))
                {
                    AddBox(ui, "Before", 900, 10);
                    AddBox(ui, "Outside", 80, 10);
                }
            });

            // Outside of the row around
            var position = new Point(700, 20);
            MoveTo(position);
            var outlines = GetOverlay().Outlines;
            var wide = Content.InspectLayout(position)!;
            var cut = Content.InspectLayout(new Point(20, 45))!;
            var outside = Content.InspectLayout(Content.Describe().Single(static entry => entry.Name == "Outside"));

            await Assert.That(outlines[^1].Color.ToArgb()).IsEqualTo(Theme.Current.ControlBoxHighlightCloseButton.ToArgb());
            await Assert.That(outlines[^1].Place).IsEqualTo(new Rectangle(0, 0, 800, 40));
            await Assert.That(outlines[1].Color.B).IsGreaterThan(outlines[1].Color.R);
            await Assert.That(wide.Box.ToString()).Contains("\nSize: 900 x 40\n");
            await Assert.That(wide.Box.ToString()).Contains("\nReaches out of the window\nReaches out of the box around it\nTests/");
            await Assert.That(wide.Around[0].ReachesOutOfWindow || wide.Around[0].ReachesOutOfParent).IsFalse();
            await Assert.That(cut.Box.ToString()).Contains("\nReaches out of the box around it\nClipped\nTests/");

            // No part in the window is left that could be clipped
            await Assert.That(outside.Box.Place).IsEqualTo(new Rectangle(900, 60, 80, 10));
            await Assert.That(outside.Box.ToString()).Contains("\nReaches out of the window\nReaches out of the box around it\nTests/");
        }

        [Test]
        public async Task HiddenOverlayPaintsNothing()
        {
            Input.Click(Find("Field"));
            MoveTo(Find("Box").Place.Location);
            var before = Content.DrawList.Rects.ToArray();

            Input.PressKey(SDL_Keycode.SDLK_F12);
            Input.PressKey(SDL_Keycode.SDLK_F12, isRepeat: true);
            TestApp.RunFrame();
            var shown = Content.DrawList.Rects.Length;
            Input.Send(SDL_EventType.SDL_EVENT_WINDOW_MOUSE_LEAVE);
            TestApp.RunFrame();
            var withoutPointer = Content.DrawList.Rects.ToArray();
            Type(SDL_Keycode.SDLK_F12);
            MoveTo(Find("Box").Place.Location);

            await Assert.That(shown).IsGreaterThan(before.Length);
            await Assert.That(withoutPointer.SequenceEqual(before)).IsTrue();
            await Assert.That(Content.DrawList.Rects.ToArray().SequenceEqual(before)).IsTrue();
        }

        [Test]
        public async Task CopiesTheSourceLineOnlyWhileShown()
        {
            Text = "text";
            Input.Click(Find("Field"));
            MoveTo(Find("Box").Place.Location);
            Type(SDL_Keycode.SDLK_A, SDL_Keymod.SDL_KMOD_LCTRL);
            Type(SDL_Keycode.SDLK_F12);
            Type(SDL_Keycode.SDLK_C, SDL_Keymod.SDL_KMOD_LCTRL);
            var copied = Platform.CopiedText;
            Type(SDL_Keycode.SDLK_F12);
            Type(SDL_Keycode.SDLK_C, SDL_Keymod.SDL_KMOD_LCTRL);

            await Assert.That(copied).IsEqualTo($"Tests/Viewer/LayoutInspectorTest.cs:{BoxLine}");
            await Assert.That(Platform.CopiedText).IsEqualTo("text");
        }

        [Test]
        public async Task ContentTakesInputBelowTheOverlay()
        {
            Type(SDL_Keycode.SDLK_F12);
            Input.Click(Find("Field"));
            Input.TypeText("abc");
            TestApp.RunFrame();

            await Assert.That(Text).IsEqualTo("abc");
        }

        [Test]
        public void RepeatedFrameWithTheOverlayAllocatesNothing()
        {
            Show(static ui =>
            {
                using (ui.Row("Name:"))
                {
                    ui.Button("Browse");
                    ui.Label("Text");
                    ui.Label($"Formatted {1}");
                }
            });

            foreach (var entry in Content.Describe())
            {
                MoveTo(entry.Bounds.Location + entry.Bounds.Size / 2);

                // Check that the overlay shows, which throws without a label
                GetOverlay();

                Type(SDL_Keycode.SDLK_F12);
                RepeatedFrame.AllocatesNothing(() => Content.Build(WindowSize, 1, TimeSpan.Zero));
                Type(SDL_Keycode.SDLK_F12);
            }
        }
#else
        [Test]
        public async Task ReleaseBuildHasNoOverlay()
        {
            MoveTo(Find("Box").Place.Location);
            var before = Content.DrawList.Rects.ToArray();
            Type(SDL_Keycode.SDLK_F12);

            await Assert.That(Content.DrawList.Rects.ToArray().SequenceEqual(before)).IsTrue();
        }
#endif
    }
}
