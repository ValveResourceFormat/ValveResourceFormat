using System.Threading;
using System.Threading.Tasks;
using ValveResourceFormat.UI.Text;

namespace Tests.Viewer
{
    /// <summary>Tests of the search in a text.</summary>
    public class TextSearchTest
    {
        /// <summary>Repeats a search from the start of the text. The expected matches have the line, the column and the text.</summary>
        [Test]
        [Arguments("a.b axb\nA.B", "a.b", "", "1:0 a.b|2:0 A.B|1:0 a.b")]
        [Arguments("a.b\nA.B", "a.b", "case", "1:0 a.b|1:0 a.b")]
        [Arguments("cat scatter\ncat", "cat", "word", "1:0 cat|2:0 cat|1:0 cat")]
        [Arguments("ab cd\r\nef", @"^\w|\w$", "regex", "1:0 a|1:4 d|2:0 e|2:1 f|1:0 a")]
        [Arguments("a\n\nb\n", "^$", "regex", "2:0 |4:0 |2:0 ")]
        [Arguments("aaaa", "aa", "", "1:0 aa|1:2 aa|1:0 aa")]
        [Arguments("cat\nscatter", "s|c", "regex word", "")]
        [Arguments("a b\nc", @"b\s+c|\n", "regex", "")]
        public async Task MatchesFollowEachOther(string text, string pattern, string options, string expected)
            => await Assert.That(FindAll(text, pattern, options, isBackwards: false, expected.Split('|').Length)).IsEqualTo(expected);

        [Test]
        [Arguments("a.b axb\nA.B", "a.b", "regex", "2:0 A.B|1:4 axb|1:0 a.b|2:0 A.B")]
        [Arguments("a\n\nb\n", "^$", "regex", "4:0 |2:0 |4:0 ")]
        [Arguments("ab", "b|", "regex", "1:2 |1:1 b|1:0 |1:2 ")]
        public async Task PreviousMatchesFollowEachOther(string text, string pattern, string options, string expected)
            => await Assert.That(FindAll(text, pattern, options, isBackwards: true, expected.Split('|').Length)).IsEqualTo(expected);

        private static string FindAll(string text, string pattern, string options, bool isBackwards, int count)
        {
            var document = new TextDocument(new TextBlock(text.AsMemory()));
            var search = new TextSearch(
                pattern,
                MatchesCase: options.Contains("case", StringComparison.Ordinal),
                MatchesWord: options.Contains("word", StringComparison.Ordinal),
                IsRegex: options.Contains("regex", StringComparison.Ordinal));

            var matches = new List<string>();
            var selection = default(TextRange);

            for (var i = 0; i < count; i++)
            {
                if (search.Find(document, selection, isBackwards, CancellationToken.None) is not { } match)
                {
                    break;
                }

                var found = document.GetLine(match.Start.Line).Text[match.Start.Column..match.End.Column];
                matches.Add($"{match.Start.Line + 1}:{match.Start.Column} {found}");
                selection = match;
            }

            return string.Join('|', matches);
        }
    }
}
