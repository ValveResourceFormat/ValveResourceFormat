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
            var line = default(TextLine);

            while (line.EndPiece < text.PieceCount)
            {
                line = text.GetNextLine(line, FontSize, width);
                var characters = text.Glyphs[line.FirstGlyph..line.EndGlyph].ToArray().Select(glyph => text.Text[glyph.Cluster]);

                lines.Add((string.Concat(characters), line.Width));
            }

            return lines;
        }

        [Test]
        public async Task WrappedLinesFitTheWidth()
        {
            const string Text = "Reads materials/de_inferno/brick_01.vmat_c and twenty-one others";

            var shaped = Fonts.Shape(Text);
            var measured = shaped.Measure(FontSize, int.MaxValue);
            var lineHeight = measured.Height;
            var previousCount = int.MaxValue;

            for (var width = measured.UnbrokenWidth; width <= measured.Width; width++)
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
        public async Task WordIsBrokenOnlyWhenItDoesNotFitAlone()
        {
            var shaped = Fonts.Shape("HH HHHHH H  HH");
            var lines = GetLines(shaped, GetWidth("HHH"));
            var narrowLines = GetLines(shaped, width: 0);

            await Assert.That(string.Join('|', lines.Select(line => line.Text))).IsEqualTo("HH |HHH|HH |H  |HH");
            await Assert.That(string.Join('|', narrowLines.Select(line => line.Text))).IsEqualTo("H|H |H|H|H|H|H |H  |H|H");
        }

        [Test]
        public async Task BrokenWordKeepsWholeCharacters()
        {
            string[] characters = ["a", "e\u0301", "👩‍👩‍👧", "👍🏽", "🇨🇿", "1\uFE0F\u20E3", "𠀀", "x"];
            var text = string.Concat(characters);

            using (var queue = new TestTextQueue(Fonts))
            {
                Fonts.Shape(text);
                queue.RunUntilIdle();
            }

            var shaped = Fonts.Shape(text);
            var starts = new List<int>();
            var line = default(TextLine);

            while (line.EndPiece < shaped.PieceCount)
            {
                line = shaped.GetNextLine(line, FontSize, width: 0);
                starts.Add(shaped.Glyphs[line.FirstGlyph].Cluster);
            }

            var expected = characters.Select((_, i) => characters.Take(i).Sum(character => character.Length));

            await Assert.That(string.Join(' ', starts)).IsEqualTo(string.Join(' ', expected));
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
        public async Task GlyphsOfPassedSizesAreNotRasterized()
        {
            var shaped = Fonts.Shape("é").Glyphs[0];
            var glyphs = new List<Glyph>();
            var build = 0L;

            void Request(int size)
            {
                build = Fonts.BeginBuild(build);
                glyphs.Add(Fonts.GetGlyph(new GlyphKey(shaped.Font!, shaped.Id, size, 0), isUrgent: false));
            }

            using (var queue = new TestTextQueue(Fonts))
            {
                // A fast zoom requests a new size in each build
                for (var size = 20; size < 70; size++)
                {
                    Request(size);
                }

                queue.RunUntilIdle();
                Request(20);
                queue.RunUntilIdle();
            }

            await Assert.That(glyphs[0].Image).IsNull();
            await Assert.That(glyphs[^2].Image).IsNotNull();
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
