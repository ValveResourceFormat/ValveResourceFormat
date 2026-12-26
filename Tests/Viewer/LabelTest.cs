using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using Source2Viewer.UI.Controls;
using Source2Viewer.UI.Core;
using Source2Viewer.UI.Drawing;
using Source2Viewer.UI.Text;

namespace Tests.Viewer
{
    public class LabelTest
    {
        private const string Text = "Reads all files of the package";

        private readonly Fonts fonts = new();

        /// <summary>Glyphs that a window has painted, from left to right.</summary>
        private static DrawRect[] GetGlyphs(UiWindow window)
            => [.. window.DrawList.Rects.ToArray().Where(rect => rect.Texture == TextureKind.Glyph)];

        private DrawRect[] Draw(Action<Ui> build, int width, float scale = 1)
        {
            var window = new UiWindow(fonts, build);
            window.Build(new Size(width, 500), scale, TimeSpan.Zero);
            return GetGlyphs(window);
        }

        [Test]
        public async Task TextIsCutWithDots()
        {
            var whole = Draw(ui => ui.Label(Text), 500);
            var dots = Draw(ui => ui.Label("..."), 500);
            var width = (int)whole[^1].Place.Z / 2;
            var cut = Draw(ui => ui.Label(Text), width);
            var isDot = cut.Select(glyph => glyph.TextureOrigin.Y == dots[0].TextureOrigin.Y && glyph.Place.Y == dots[0].Place.Y).ToArray();

            await Assert.That(whole.Length).IsEqualTo(Text.Replace(" ", "", StringComparison.Ordinal).Length);
            await Assert.That(cut.Length).IsLessThan(whole.Length);
            await Assert.That(cut[^1].Place.Z).IsLessThanOrEqualTo(width);
            await Assert.That(isDot.Skip(cut.Length - 3).All(dot => dot)).IsTrue();
            await Assert.That(isDot.SkipLast(3).Any(dot => dot)).IsFalse();
        }

        [Test]
        public async Task CutTextNeverLeavesItsPlace()
        {
            for (var width = 1; width < 60; width++)
            {
                var glyphs = Draw(ui => ui.Label(Text), width);
                await Assert.That(glyphs.All(glyph => glyph.Place.Z <= width)).IsTrue();
            }

            // A single dot is left in the smallest places
            await Assert.That(Draw(ui => ui.Label(Text), 5).Length).IsEqualTo(1);
        }

        [Test]
        public async Task WrappedTextMovesTheNextControlDown()
        {
            static void Build(Ui ui)
            {
                ui.Label("HH HH HH", wraps: true);
                ui.Label("H");
            }

            // Capitals of the same line end at the same height
            var wide = Draw(Build, 500).Select(glyph => glyph.Place.W).Distinct().ToArray();
            var narrow = Draw(Build, 25).Select(glyph => glyph.Place.W).Distinct().ToArray();
            var lineHeight = wide[1] - wide[0];

            await Assert.That(wide.Length).IsEqualTo(2);
            await Assert.That(narrow.Length).IsEqualTo(4);
            await Assert.That(narrow[^1] - narrow[0]).IsEqualTo(lineHeight * 3);
        }

        [Test]
        public async Task TextFollowsTheScale()
        {
            static void Build(Ui ui)
            {
                ui.Label("H");
                ui.Label("H", TextSize.Small);
            }

            // Capitals always end at whole pixels
            var heights = new[] { 1, 1.5f, 2 }.Select(scale => Draw(Build, 500, scale)).Select(glyphs => string.Join(' ', glyphs.Select(glyph => glyph.Place.W - glyph.Place.Y)));

            await Assert.That(string.Join(", ", heights)).IsEqualTo("9 9, 15 13, 20 17");
        }

        [Test]
        public async Task EmojiKeepsItsOwnColors()
        {
            var window = new UiWindow(fonts, ui => ui.Label("H 😀"));

            using (var queue = new TestTextQueue(fonts))
            {
                queue.BuildUntilComplete(window, new Size(500, 500));
            }

            var emoji = window.DrawList.Rects[^1];
            var upload = fonts.ColorAtlas.Uploads.ToArray().Single();

            await Assert.That(GetGlyphs(window).Length).IsEqualTo(1);
            await Assert.That(emoji.Texture).IsEqualTo(TextureKind.ColorGlyph);
            await Assert.That(emoji.TopLeftColor).IsEqualTo(0xFFFFFFFF);
            await Assert.That(emoji.TextureOrigin).IsEqualTo(new Vector2(upload.Place.X, upload.Place.Y));

            // At least one pixel is not gray
            await Assert.That(upload.Pixels.ToArray().Chunk(4).Any(pixel => pixel[0] != pixel[2])).IsTrue();
        }

        [Test]
        public async Task GlyphsAreDrawnAgainAfterTheyMovedInTheAtlas()
        {
            var window = new UiWindow(fonts, ui => ui.Label(Text));
            var otherWindow = new UiWindow(fonts, ui => ui.Label("ABCDEFGHIJKLMNOPQRSTUVWXYZ"));
            var size = new Size(5000, 500);

            window.Build(size, 1, TimeSpan.Zero);
            var before = window.NeedsBuild(size, 1, TimeSpan.Zero);

            // Fills the atlas with large glyphs
            for (var scale = 5; scale < 20; scale++)
            {
                otherWindow.Build(size, scale, TimeSpan.Zero);
            }

            var afterwards = window.NeedsBuild(size, 1, TimeSpan.Zero);
            window.Build(size, 1, TimeSpan.Zero);

            await Assert.That(before).IsFalse();
            await Assert.That(afterwards).IsTrue();
            await Assert.That(window.NeedsBuild(size, 1, TimeSpan.Zero)).IsFalse();
        }

        [Test]
        public void RepeatedTextAllocatesNothing()
        {
            var window = new UiWindow(fonts, ui =>
            {
                ui.Label(Text);
                ui.Label("Sphinx of black quartz, judge my vow", wraps: true);
                ui.NextMaxWidth(50);
                ui.Label(Text);
            });

            RepeatedFrame.AllocatesNothing(() => window.Build(new Size(100, 500), 1, TimeSpan.Zero));
        }

        [Test]
        public void ChangingTextAllocatesNothing()
        {
            var number = 1000.0;
            var size = new Size(500, 500);
            var window = new UiWindow(fonts, ui => ui.Label($"Größe: {number:0.00} (日本)"));

            void BuildNext()
            {
                number += 1.01;
                window.Build(size, 1, TimeSpan.Zero);
            }

            using var queue = new TestTextQueue(fonts);

            // Every digit needs its glyphs at each pixel offset
            for (var i = 0; i < 1000; i++)
            {
                BuildNext();
                queue.RunUntilIdle();
            }

            RepeatedFrame.AllocatesNothing(BuildNext);
        }

        // The theme must not change between the builds, because the rectangles are compared with their colors
        [Test]
        [NotInParallel(nameof(Theme))]
        public async Task FormattedTextFollowsItsValue()
        {
            var number = 1;
            var window = new UiWindow(fonts, ui => ui.Label($"{number}"));
            var expected = Draw(ui => ui.Label("23"), 500);

            window.Build(new Size(500, 500), 1, TimeSpan.Zero);
            number = 23;
            window.Build(new Size(500, 500), 1, TimeSpan.Zero);

            await Assert.That(GetGlyphs(window).SequenceEqual(expected)).IsTrue();
        }
    }
}
