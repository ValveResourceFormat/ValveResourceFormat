using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.UI.Text;

namespace Tests.Viewer
{
    /// <summary>Tests of the text behind the text viewer: lines, cells, caret and encodings.</summary>
    public class TextDocumentTest
    {
        private static TextDocument Create(string text) => new(new TextBlock(text.AsMemory()));

        [Test]
        [Arguments("", "")]
        [Arguments("a\nb\r\nc\rd", "a|b|c|d")]
        [Arguments("a\n", "a|")]
        [Arguments("\r\n\n\r", "|||")]
        [Arguments("a\u0085b\u2028c\fd", "a\u0085b\u2028c\fd")]
        public async Task LinesEndAtLineBreaks(string text, string expected)
        {
            var document = Create(text);
            var lines = Enumerable.Range(0, document.LineCount).Select(line => document.GetLine(line).Text.ToString());

            await Assert.That(string.Join('|', lines)).IsEqualTo(expected);
            await Assert.That(string.Concat(document.GetText(default, document.End))).IsEqualTo(text);
        }

        [Test]
        public async Task BlocksFollowEachOther()
        {
            var document = Create("a\nb");
            document.Add(new TextBlock("wide line\nd".AsMemory()));

            await Assert.That(document.LineCount).IsEqualTo(4);
            await Assert.That(document.GetLine(2).Text.ToString()).IsEqualTo("wide line");
            await Assert.That(document.WidestLine).IsEqualTo(9);

            var parts = document.GetText(new TextPlace(1, 0), new TextPlace(2, 4)).Select(static part => part.ToString());
            await Assert.That(string.Join('|', parts)).IsEqualTo("b|wide");
        }

        [Test]
        [Arguments("a\nb", new[] { 0, 2 }, "")]
        [Arguments("a\nb\nc", new[] { 0, 4 }, "0-1")]
        [Arguments("a\r\nb\nc\nd\ne", new[] { 0, 3, 7 }, "1-2 3-4")]
        public async Task PartsWithSeveralLinesFold(string text, int[] partStarts, string expected)
        {
            var document = new TextDocument(new TextBlock(text.AsMemory(), [], partStarts));
            var folds = Enumerable.Range(0, document.LineCount).Select(document.GetFold).Where(static fold => fold != null);

            await Assert.That(string.Join(' ', folds.Select(static fold => $"{fold!.Value.Start}-{fold.Value.End}"))).IsEqualTo(expected);
        }

        // The expected cells are those behind each character
        [Test]
        [Arguments("\ta", "4 5")]
        [Arguments("abc\t\td", "1 2 3 4 8 9")]
        [Arguments("日a", "2 3")]
        [Arguments("e\u0301a", "1 2")]
        [Arguments("👩‍👩‍👧❤️🇩🇪a", "2 4 6 7")]
        [Arguments("\u0301", "1")]
        [Arguments("\uD83Da", "1 2")]
        public async Task CharactersTakeWholeCells(string text, string expected)
        {
            var line = Create(text).GetLine(0);
            var cells = new List<long>();
            var column = 0;

            while (column < text.Length)
            {
                var next = line.GetNextColumn(column);
                cells.Add(line.GetCell(next));

                await Assert.That(line.GetPreviousColumn(next)).IsEqualTo(column);
                await Assert.That(line.GetColumn(line.GetCell(column))).IsEqualTo(column);
                column = next;
            }

            await Assert.That(string.Join(' ', cells)).IsEqualTo(expected);
        }

        /// <summary>A long line is read from a part in the middle, with the same result as from the start.</summary>
        [Test]
        public async Task LongLineHasTheSameCells()
        {
            var text = string.Concat(Enumerable.Range(0, 1000).Select(static i => (i % 5) switch
            {
                0 => "\t",
                1 => "日",
                2 => "e\u0301\u0302",
                _ => "plain",
            }));
            var document = Create($"short\n{text}\n{text}");

            foreach (var line in new[] { document.GetLine(1), document.GetLine(2) })
            {
                var differences = 0;
                var reader = new LineReader(text, 0, 0);

                while (reader.MoveNext())
                {
                    var isSame = line.GetCell(reader.Column) == reader.Cell
                        && line.GetColumn(reader.Cell) == reader.Column
                        && line.GetPreviousColumn(reader.EndColumn) == reader.Column;

                    differences += isSame ? 0 : 1;
                }

                var end = reader.EndCell;
                await Assert.That(differences).IsEqualTo(0);
                await Assert.That(document.WidestLine).IsEqualTo(end);
            }
        }

        /// <summary>Moves the caret, which "|" marks in the text, until it stays.</summary>
        [Test]
        [Arguments(true, "|  one_1 (two)\n \n  é\u0301b\tc", "  |one_1 (two)", "  one_1 |(two)", "  one_1 (|two)", "  one_1 (two|)", "  one_1 (two)|", " |", "  |é\u0301b\tc", "  é\u0301b\t|c", "  é\u0301b\tc|")]
        [Arguments(false, "a.b\n  cd  |", "  |cd  ", "|  cd  ", "a.b|", "a.|b", "a|.b", "|a.b")]
        public async Task CaretMovesByWords(bool isRight, string text, params string[] expected)
        {
            var linesBefore = text[..text.IndexOf('|', StringComparison.Ordinal)].Split('\n');
            var document = Create(text.Replace("|", "", StringComparison.Ordinal));
            var selection = new TextSelection(new DocumentRows(document));
            selection.MoveTo(new TextPlace(linesBefore.Length - 1, linesBefore[^1].Length), extends: false);

            var places = new List<string>();
            TextPlace last;

            do
            {
                last = selection.Caret;

                if (isRight)
                {
                    selection.MoveRight(byWord: true, extends: false);
                }
                else
                {
                    selection.MoveLeft(byWord: true, extends: false);
                }

                places.Add(document.GetLine(selection.Caret.Line).Text.ToString().Insert(selection.Caret.Column, "|"));
            }
            while (selection.Caret != last);

            places.RemoveAt(places.Count - 1);
            await Assert.That(string.Join('\n', places)).IsEqualTo(string.Join('\n', expected));
        }

        [Test]
        public async Task CaretKeepsTheColumnOverShorterLines()
        {
            var selection = new TextSelection(new DocumentRows(Create("\t\tabc\nx\n日本語日本語\n12345678901")));
            selection.MoveToLineEnd(extends: false);

            selection.MoveDown(extends: false);
            await Assert.That(selection.Caret).IsEqualTo(new TextPlace(1, 1));
            selection.MoveDown(extends: false);
            await Assert.That(selection.Caret).IsEqualTo(new TextPlace(2, 6));
            selection.MoveDown(extends: false);
            await Assert.That(selection.Caret).IsEqualTo(new TextPlace(3, 11));
            selection.MoveUp(extends: true);
            selection.MoveDown(extends: true);
            await Assert.That(selection.HasSelection).IsFalse();
        }

        [Test]
        public async Task KeysAtTheEndsOfTheTextKeepColumnAndSelection()
        {
            var selection = new TextSelection(new DocumentRows(Create("first word\n")));
            selection.MoveTo(new TextPlace(0, 8), extends: false);

            // Also when the key repeats in the last line
            selection.MoveDown(extends: false);
            selection.MoveDown(extends: false);
            selection.MoveByRows(10, extends: false);
            selection.MoveUp(extends: false);
            await Assert.That(selection.Caret).IsEqualTo(new TextPlace(0, 8));

            selection.SelectWord(selection.Caret);
            selection.MoveUp(extends: false);
            await Assert.That(selection.HasSelection).IsTrue();
        }

        [Test]
        public async Task SelectionEndsOnTheSideOfTheDirection()
        {
            var selection = new TextSelection(new DocumentRows(Create("abc\ndef\nghi")));
            var start = new TextPlace(0, 1);
            var end = new TextPlace(1, 2);

            Select(start, end);
            selection.MoveLeft(byWord: false, extends: false);
            await Assert.That(selection.Caret).IsEqualTo(start);

            Select(end, start);
            selection.MoveLeft(byWord: false, extends: false);
            await Assert.That(selection.Caret).IsEqualTo(new TextPlace(0, 0));

            Select(end, start);
            selection.MoveDown(extends: false);
            await Assert.That(selection.Caret).IsEqualTo(end);

            Select(start, end);
            selection.MoveDown(extends: false);
            await Assert.That(selection.Caret).IsEqualTo(new TextPlace(2, 2));

            void Select(TextPlace anchor, TextPlace caret)
            {
                selection.MoveTo(anchor, extends: false);
                selection.MoveTo(caret, extends: true);
            }
        }

        [Test]
        [Arguments("FF FE 00 00 61 00 00 00", "a")]
        [Arguments("00 00 FE FF 00 00 00 61", "a")]
        [Arguments("FF FE 61 00 62", "a\uFFFD")]
        [Arguments("FE FF 00 61", "a")]
        [Arguments("EF BB BF 61 00 62 00", "a\0b\0")]
        [Arguments("61 E9 62", "a\uFFFDb")]
        [Arguments("61 00 00", "a")]
        [Arguments("61 00 62", null)]
        [Arguments("00 61", null)]
        [Arguments("", "")]
        public async Task BytesCountAsText(string bytes, string? expected)
        {
            var characters = TextDecoder.Decode(Convert.FromHexString(bytes.Replace(" ", "", StringComparison.Ordinal)), CancellationToken.None);
            var text = characters == null ? null : new string(characters);
            await Assert.That(text).IsEqualTo(expected);
        }

        /// <summary>A character of three bytes lies over the end of each chunk that is decoded.</summary>
        [Test]
        public async Task LongTextIsDecodedInChunks()
        {
            var expected = new string('日', 1_000_000);
            var text = TextDecoder.Decode(Encoding.UTF8.GetBytes(expected), CancellationToken.None);
            await Assert.That(text.AsSpan().SequenceEqual(expected)).IsTrue();
        }
    }
}
