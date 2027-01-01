using System.Threading.Tasks;
using ValveResourceFormat.UI.Syntax;
using ValveResourceFormat.UI.Text;

namespace Tests.Viewer
{
    /// <summary>Tests of the rows on the screen, with folded blocks.</summary>
    public class DocumentRowsTest
    {
        [Test]
        public async Task CaretStopsBesideFoldedBlockAtTheEdge()
        {
            const string Line = "one two three four";
            var rows = CreateFolded($"{{\n}}\n{Line}\n{{\n}}", 0, 3);
            var selection = new TextSelection(rows);

            selection.MoveTo(new TextPlace(2, 0), extends: false);
            selection.MoveUp(extends: false);
            await Assert.That(selection.Caret).IsEqualTo(new TextPlace(2, 0));

            selection.MoveTo(new TextPlace(2, Line.Length), extends: false);
            selection.MoveDown(extends: false);
            await Assert.That(selection.Caret).IsEqualTo(new TextPlace(2, Line.Length));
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

        /// <summary>Adds lines, and folds and opens random blocks. The rows always contain all lines that show, once and in order.</summary>
        [Test]
        public async Task EveryRowIsFoundFromBothSides()
        {
            var random = new Random(1);
            string[] parts = ["word", "{\n", "}\n", "\n"];
            var differences = 0;

            for (var i = 0; i < 4; i++)
            {
                var document = new TextDocument(new TextBlock(string.Concat(random.GetItems(parts, 1000)).AsMemory(), SyntaxLanguage.KeyValues));
                var rows = new DocumentRows(document);

                for (var change = 0; change < 6; change++)
                {
                    document.Add(new TextBlock(string.Concat(random.GetItems(parts, 50)).AsMemory(), SyntaxLanguage.KeyValues));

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
            var row = -1;

            for (var line = 0; line < document.LineCount; line++)
            {
                var isHidden = rows.GetFolded(line) is { } fold && fold.Start != line;

                if (!isHidden)
                {
                    row++;
                    differences += rows.GetLineAt(row) == line ? 0 : 1;
                }

                differences += rows.GetRow(line) == row ? 0 : 1;
            }

            differences += rows.RowCount == row + 1 ? 0 : 1;
            return differences;
        }
    }
}
