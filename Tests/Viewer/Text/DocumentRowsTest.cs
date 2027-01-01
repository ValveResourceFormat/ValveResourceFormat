using System.Linq;
using System.Text;
using System.Threading.Tasks;
using ValveResourceFormat.UI.Syntax;
using ValveResourceFormat.UI.Text;

namespace Tests.Viewer
{
    /// <summary>Tests of the rows on the screen, with folded blocks and wrapped lines.</summary>
    public class DocumentRowsTest
    {
        [Test]
        [Arguments("one two three", 8, "one two |three")]
        [Arguments("one two", 7, "one two")]
        [Arguments("  abcdef gh ij", 8, "  abcdef |gh ij")]
        [Arguments("  abcdef ", 8, "  abcdef| ")]
        [Arguments("  abcdefghij", 8, "  abcdef|ghij")]
        [Arguments("日本語", 4, "日本|語")]
        [Arguments("か\u3099か\u3099か\u3099。ab", 6, "か\u3099か\u3099|か\u3099。ab")]
        [Arguments("", 8, "")]
        public async Task LinesBreakBetweenWords(string text, int columns, string expected)
        {
            var rows = new DocumentRows(new TextDocument(new TextBlock(text.AsMemory())));
            rows.Wrap(columns, jobs: null);
            await Assert.That(string.Join('|', GetRows(rows).Select(row => text[row.Start..row.End]))).IsEqualTo(expected);
        }

        [Test]
        public async Task CaretStopsBesideFoldedBlockAtTheEdge()
        {
            const string Line = "one two three four";
            var rows = CreateFolded($"{{\n}}\n{Line}\n{{\n}}", 0, 3);
            var selection = new TextSelection(rows);
            rows.Wrap(8, jobs: null);

            selection.MoveTo(new TextPlace(2, 0), extends: false);
            selection.MoveUp(extends: false);
            await Assert.That(selection.Caret).IsEqualTo(new TextPlace(2, 0));

            selection.MoveTo(new TextPlace(2, Line.Length), extends: false);
            var lastRow = rows.GetRow(selection.Caret);
            selection.MoveDown(extends: false);
            await Assert.That(rows.GetRow(selection.Caret)).IsEqualTo(lastRow);
        }

        [Test]
        public async Task CaretLeavesSelectedFoldedBlock()
        {
            var rows = CreateFolded("a\n{\n  b\n}", 1);
            var selection = new TextSelection(rows);

            selection.SelectBlock(rows.Document.GetFold(1)!.Value);
            selection.MoveRight(byWord: false, extends: false);
            await Assert.That(selection.Caret).IsEqualTo(new TextPlace(0, 0));
        }

        private static DocumentRows CreateFolded(string text, params int[] foldedLines)
        {
            var document = new TextDocument(new TextBlock(text.AsMemory(), SyntaxLanguage.KeyValues));
            var rows = new DocumentRows(document);

            foreach (var line in foldedLines)
            {
                rows.SetFolded(document.GetFold(line)!.Value, isFolded: true);
            }

            return rows;
        }

        /// <summary>Adds lines, and folds and opens random blocks at random widths. The rows always contain all lines that show, once and in order.</summary>
        [Test]
        public async Task EveryRowIsFoundFromBothSides()
        {
            var random = new Random(1);
            string[] parts = ["word ", "word", "\t", "日本", " ", "{\n", "}\n", "\n", new('x', 90)];

            // So long that it breaks at fixed cells
            var longLine = string.Concat(Enumerable.Repeat("a\t日 b", 400));
            var differences = 0;

            for (var i = 0; i < 4; i++)
            {
                var document = new TextDocument(new TextBlock($"{string.Concat(random.GetItems(parts, 1000))}{longLine}".AsMemory(), SyntaxLanguage.KeyValues));
                var rows = new DocumentRows(document);

                for (var change = 0; change < 6; change++)
                {
                    int? columns = change % 3 == 0 ? null : random.Next(16, 80);
                    rows.Wrap(columns, jobs: null);

                    // The last line is the first one that somebody asks for
                    document.Add(new TextBlock(string.Concat(random.GetItems(parts, 50)).AsMemory(), SyntaxLanguage.KeyValues));
                    differences += rows.GetRow(document.End) == rows.RowCount - 1 ? 0 : 1;

                    if (document.GetFold(random.Next(document.LineCount)) is { } fold)
                    {
                        rows.SetFolded(fold, !rows.IsFolded(fold));
                    }

                    differences += CountDifferences(rows, document);
                }
            }

            await Assert.That(differences).IsEqualTo(0);
        }

        private static int CountDifferences(DocumentRows rows, TextDocument document)
        {
            var differences = 0;
            var shown = new StringBuilder();
            var expected = new StringBuilder();
            var index = 0L;

            foreach (var row in GetRows(rows))
            {
                var line = document.GetLine(row.Line);
                var place = new TextPlace(row.Line, row.Start);

                differences += rows.GetRowAt(index) == row ? 0 : 1;
                differences += rows.GetRow(place) == index ? 0 : 1;
                differences += rows.GetPlace(index, rows.GetCell(place)) == place ? 0 : 1;

                shown.Append(line.Text[row.Start..row.End]);
                index++;
            }

            for (var line = 0; line < document.LineCount; line++)
            {
                var isHidden = rows.GetFolded(line) is { } fold && fold.Start != line;

                if (!isHidden)
                {
                    expected.Append(document.GetLine(line).Text);
                }
            }

            differences += rows.RowCount == index ? 0 : 1;
            differences += shown.Equals(expected) ? 0 : 1;
            return differences;
        }

        private static List<TextRow> GetRows(DocumentRows rows)
        {
            var all = new List<TextRow>();

            for (TextRow? row = rows.GetRowAt(0); row != null; row = rows.GetNextRow(row.Value))
            {
                all.Add(row.Value);
            }

            return all;
        }
    }
}
