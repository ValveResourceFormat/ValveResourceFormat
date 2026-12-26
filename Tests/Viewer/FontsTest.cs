using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Text;

namespace Tests.Viewer
{
    public class FontsTest
    {
        private const int FontSize = 13;

        private readonly Fonts Fonts = new();

        private int GetWidth(string text) => Fonts.Shape(text).Measure(FontSize, int.MaxValue).Width;

        private static ushort[] GetIds(ShapedText text) => [.. text.Glyphs.ToArray().Select(glyph => glyph.Id)];

        /// <summary>Gets the text and width of each line at a width.</summary>
        private static List<(string Text, int Width)> GetLines(ShapedText text, int width)
        {
            var lines = new List<(string Text, int Width)>();
            var piece = 0;

            while (piece < text.PieceCount)
            {
                var line = text.GetLine(piece, FontSize, width);
                var characters = text.Glyphs[line.FirstGlyph..line.EndGlyph].ToArray().Select(glyph => text.Text[glyph.Cluster]);

                lines.Add((string.Concat(characters), line.Width));
                piece = line.EndPiece;
            }

            return lines;
        }

        // The sizes that Windows gives to fonts of 10 and 9 points
        [Test]
        [Arguments(10, 1f, 13)]
        [Arguments(10, 1.5f, 20)]
        [Arguments(10, 2f, 27)]
        [Arguments(9, 1f, 12)]
        [Arguments(9, 1.5f, 18)]
        [Arguments(9, 2f, 24)]
        public async Task FontSizeIsInWholePixels(float points, float scale, int expected)
            => await Assert.That(new Scale(scale).ToFontPixels(points)).IsEqualTo(expected);

        [Test]
        [Arguments("->")]
        [Arguments("!=")]
        public async Task NoLigatureChangesTheText(string text)
        {
            var expected = text.SelectMany(character => GetIds(Fonts.Shape(character.ToString(CultureInfo.InvariantCulture))));

            await Assert.That(GetIds(Fonts.Shape(text)).SequenceEqual(expected)).IsTrue();
        }

        [Test]
        public async Task LettersAreKerned()
            => await Assert.That(GetWidth("AVAVAVAV")).IsLessThan(GetWidth("AAAAVVVV"));

        [Test]
        public async Task WrappedLinesFitTheWidth()
        {
            const string Text = "Reads materials/de_inferno/brick_01.vmat_c and twenty-one others";

            var shaped = Fonts.Shape(Text);
            var measured = shaped.Measure(FontSize, int.MaxValue);
            var lineHeight = measured.Height;
            var previousCount = int.MaxValue;

            for (var width = measured.SmallestWidth; width <= measured.Width; width++)
            {
                var lines = GetLines(shaped, width);

                await Assert.That(lines.Max(line => line.Width)).IsLessThanOrEqualTo(width);
                await Assert.That(string.Concat(lines.Select(line => line.Text))).IsEqualTo(Text);
                await Assert.That(shaped.Measure(FontSize, width).Height).IsEqualTo(lines.Count * lineHeight);

                // More width never needs more lines
                await Assert.That(lines.Count).IsLessThanOrEqualTo(previousCount);
                previousCount = lines.Count;
            }

            await Assert.That(previousCount).IsEqualTo(1);
        }

        [Test]
        public async Task LineBreaksOfTheTextStay()
        {
            var lines = GetLines(Fonts.Shape("First\r\n\nThird\n"), int.MaxValue);

            await Assert.That(lines.Select(line => line.Text.TrimEnd()).SequenceEqual(["First", "", "Third", ""])).IsTrue();
            await Assert.That(lines[0].Width).IsEqualTo(GetWidth("First"));
            await Assert.That(lines[1].Width).IsEqualTo(0);
            await Assert.That(lines[2].Width).IsEqualTo(GetWidth("Third"));
        }

        [Test]
        public async Task ControlCharactersShowAsSpaces()
            => await Assert.That(GetIds(Fonts.Shape("a\tb\r")).SequenceEqual(GetIds(Fonts.Shape("a b ")))).IsTrue();

        [Test]
        [Arguments("שלום עולם טוב")]
        [Arguments("مرحبا أيها العالم")]
        [Arguments("abc שלום العالم def")]
        public async Task RightToLeftTextWrapsAtEachWord(string text)
        {
            using (var queue = new TestTextQueue(Fonts))
            {
                Fonts.Shape(text);
                queue.RunUntilIdle();
            }

            var shaped = Fonts.Shape(text);
            var words = text.Split(' ');
            var lines = GetLines(shaped, width: 0);

            await Assert.That(shaped.IsComplete).IsTrue();
            await Assert.That(lines.Count).IsEqualTo(words.Length);

            for (var i = 0; i < words.Length; i++)
            {
                await Assert.That(lines[i].Width).IsEqualTo(GetWidth(words[i]));
            }
        }

        [Test]
        public async Task CutTextKeepsWholeCharacters()
        {
            var font = Fonts.Shape("a").Font;

            // Some emoji have several glyphs beside each other, such as a family
            List<ShapedGlyph> glyphs =
            [
                new(font, 0, Cluster: 0, new Vector2(0, 0), End: 1),
                new(font, 0, Cluster: 1, new Vector2(1, 0), End: 2),
                new(font, 0, Cluster: 1, new Vector2(2, 0), End: 3),
                new(font, 0, Cluster: 6, new Vector2(3, 0), End: 4),
            ];

            var shaped = new ShapedText(font);
            shaped.Set("a\U0001F469\u200D\U0001F467b", glyphs, [new TextPiece(0, 4, 0, 4, EndsLine: true)]);
            var line = shaped.GetLine(0, FontSize, int.MaxValue);
            var ends = Enumerable.Range(0, 5).Select(count => shaped.GetFittingEnd(line, FontSize, count * FontSize));

            await Assert.That(string.Join(' ', ends)).IsEqualTo("0 1 1 3 4");
        }

        [Test]
        public async Task ShapedTextStaysInTheCacheWhileItShows()
        {
            var changingBuild = Fonts.BeginBuild(0);
            var hidden = Fonts.Shape("Hidden");

            // Another window builds once, and stands still afterwards
            Fonts.BeginBuild(0);
            var shown = Fonts.Shape("Shown");

            for (var i = 0; i < 5000; i++)
            {
                if (i % 100 == 0)
                {
                    changingBuild = Fonts.BeginBuild(changingBuild);
                }

                Fonts.Shape(i.ToString(CultureInfo.InvariantCulture));
            }

            await Assert.That(Fonts.Shape("Shown")).IsSameReferenceAs(shown);
            await Assert.That(Fonts.Shape("Hidden")).IsNotSameReferenceAs(hidden);
        }

        [Test]
        public async Task CharactersOfOtherFontsAreFoundInTheBackground()
        {
            const string Text = "a 日本語 😀 b";

            ShapedText? first = null, last = null;
            var window = new UiWindow(Fonts, _ => last = Fonts.Shape(Text));

            using (var queue = new TestTextQueue(Fonts))
            {
                window.Build(new Size(100, 100), 1, TimeSpan.Zero);
                first = last;
                queue.BuildUntilComplete(window, new Size(100, 100));
            }

            // Each of the four characters has a place from the start
            await Assert.That(first!.IsComplete).IsFalse();
            await Assert.That(first.Glyphs.ToArray().Count(glyph => glyph.Font == null)).IsEqualTo(4);
            await Assert.That(last!.IsComplete).IsTrue();

            // The Japanese characters share a font, which is opened only once
            var japaneseFonts = last.Glyphs[2..5].ToArray().Select(glyph => glyph.Font).Distinct().ToArray();
            await Assert.That(japaneseFonts.Length).IsEqualTo(1);
            await Assert.That(japaneseFonts[0]).IsNotSameReferenceAs(last.Font);
        }

        [Test]
        [Arguments("1\uFE0F\u20E3")]
        [Arguments("\u2764\uFE0F")]
        public async Task EmojiOfOurOwnCharactersHasTheFontOfOtherEmoji(string emoji)
        {
            using (var queue = new TestTextQueue(Fonts))
            {
                Fonts.Shape(emoji);
                Fonts.Shape("😀");
                queue.RunUntilIdle();
            }

            var font = Fonts.Shape("😀").Glyphs[0].Font;

            await Assert.That(font).IsNotSameReferenceAs(Fonts.Shape("a").Font);
            await Assert.That(Fonts.Shape(emoji).Glyphs[0].Font).IsSameReferenceAs(font);
        }

        [Test]
        public async Task GlyphsOfPassedSizesAreNotRasterized()
        {
            var shaped = Fonts.Shape("é").Glyphs[0];
            var glyphs = new List<Glyph>();

            using (var queue = new TestTextQueue(Fonts))
            {
                var build = 0L;

                // A fast zoom requests a new size in each build
                for (var size = 20; size < 70; size++)
                {
                    build = Fonts.BeginBuild(build);
                    glyphs.Add(Fonts.GetGlyph(new GlyphKey(shaped.Font!, shaped.Id, size, 0), isUrgent: false));
                }

                queue.RunUntilIdle();
            }

            await Assert.That(glyphs[0].Image).IsNull();
            await Assert.That(glyphs[^1].Image).IsNotNull();
        }

        [Test]
        public async Task FullAtlasDropsOnlyOldGlyphs()
        {
            var ids = GetIds(Fonts.Shape("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz"));
            var font = Fonts.Shape("A").Font;
            var hasMoved = false;

            Glyph[] GetGlyphs(int size) => [.. ids.Select(id => Fonts.GetGlyph(new GlyphKey(font, id, size, 0), isUrgent: true))];

            var zoomingBuild = Fonts.BeginBuild(0);
            var first = GetGlyphs(60);

            // Another window builds once, and stands still afterwards
            Fonts.BeginBuild(0);
            var still = GetGlyphs(65);

            // Each build zooms in further, as in a view that zooms its text
            for (var size = 70; size < 200; size += 5)
            {
                zoomingBuild = Fonts.BeginBuild(zoomingBuild);
                var glyphs = GetGlyphs(size);
                hasMoved |= Fonts.MakeRoom();

                var places = still.Concat(glyphs).Select(glyph => new Rectangle(glyph.AtlasPlace!.Value, glyph.Image!.Bounds.Size)).ToArray();
                var texture = new Rectangle(0, 0, Fonts.CoverageAtlas.Size, Fonts.CoverageAtlas.Size);
                var overlapCount = 0;

                for (var i = 0; i < places.Length; i++)
                {
                    for (var j = 0; j < i; j++)
                    {
                        if (places[i].IntersectsWith(places[j]))
                        {
                            overlapCount++;
                        }
                    }
                }

                await Assert.That(places.All(texture.Contains)).IsTrue();
                await Assert.That(overlapCount).IsEqualTo(0);
            }

            await Assert.That(hasMoved).IsTrue();
            await Assert.That(GetGlyphs(65).SequenceEqual(still)).IsTrue();
            await Assert.That(GetGlyphs(60).Intersect(first)).IsEmpty();
        }
    }
}
