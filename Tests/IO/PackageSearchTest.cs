using System.Text;
using System.Threading;
using System.Threading.Tasks;
using ValvePak;
using ValveResourceFormat.IO;

namespace Tests.IO
{
    public class PackageSearchTest
    {
        [Test]
        [Arguments("^two;$", true, true)]
        [Arguments(";$", true, true)]
        [Arguments(@"two;\r?$", true, true)]
        [Arguments(@"one;\r\n^two", true, false)]
        [Arguments("one;.+two", false, false)]
        [Arguments("one$", false, false)]
        public async Task RegexMatchesLinesWithAnyEnding(string pattern, bool matchesCrLf, bool matchesLf)
        {
            var query = new PackageSearchQuery(pattern, PackageSearchType.FileContents, UseRegex: true);

            using (Assert.Multiple())
            {
                await Assert.That(IsMatch("one;\r\ntwo;\r\nthree", query)).IsEqualTo(matchesCrLf);
                await Assert.That(IsMatch("one;\ntwo;\nthree", query)).IsEqualTo(matchesLf);
            }
        }

        [Test]
        public async Task CancelEndsASearchInNames()
        {
            using var package = new Package();
            var file = package.AddFile("file.txt", []);
            var query = new PackageSearchQuery("file", PackageSearchType.FileName);

            var (matches, _) = PackageSearch.Find(package, [file], query, cancellationToken: new CancellationToken(canceled: true));
            await Assert.That(matches).IsEmpty();
        }

        private static bool IsMatch(string contents, PackageSearchQuery query)
        {
            using var package = new Package();
            var file = package.AddFile("file.txt", Encoding.UTF8.GetBytes(contents));
            return PackageSearch.Find(package, [file], query).Matches.Contains(file);
        }
    }
}
