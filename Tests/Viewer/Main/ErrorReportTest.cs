using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Web;
using ValveResourceFormat.App.Main;

namespace Tests.Viewer
{
    public class ErrorReportTest
    {
        [Test]
        [Arguments(@"C:\Users\Some One\broken.vpk", "broken.vpk")]
        [Arguments("vpk:C:/Users/Some One/a.vpk:maps/b.txt", "b.txt")]
        [Arguments("steam:730/game/csgo/a.vpk", "steam:730/game/csgo/a.vpk")]
        [Arguments("vpk:steam:730/game/csgo/a.vpk:maps/b.txt", "vpk:steam:730/game/csgo/a.vpk:maps/b.txt")]
        [Arguments("vpk:steam:730/game/csgo_addons/some_one/a.vpk:maps/100%25.txt", "100%.txt")]
        [Arguments("steam:730/content/csgo_addons/some_one/a.vmdl", "a.vmdl")]
        [Arguments(null, "")]
        public async Task IssueNamesTheFileWithoutAFolderOfTheUser(string? context, string expected)
        {
            var url = ErrorReport.CreateIssueUrl(new InvalidDataException("Broken"), context);

            await Assert.That(HttpUtility.ParseQueryString(new Uri(url).Query)["file"]).IsEqualTo(expected);
        }

        [Test]
        [Arguments(@"File 'C:\Users\Some One\broken.vpk' does not exist.", "File 'broken.vpk' does not exist.")]
        [Arguments(@"Failed at C:\Users\Some One\broken.vpk: end", "Failed at broken.vpk: end")]
        [Arguments("Failed in vpk:C:/Users/Some One/other.vpk:maps/b.txt", "Failed in vpk:<path>:maps/b.txt")]
        [Arguments(@"No access to 'D:\Some One'.", "No access to '<path>'.")]
        [Arguments(@"No access to ""\\server\Some One\a.txt"".", @"No access to ""<path>"".")]
        [Arguments("No access to '//server/Some One/a.txt'.", "No access to '<path>'.")]
        [Arguments(@"No access to '\\?\UNC\server\Some One\a.txt'.", "No access to '<path>'.")]
        [Arguments(@"Access to the path 'C:\Users\Dave O'Brien' is denied.", "Access to the path '<path>' is denied.")]
        [Arguments(@"Failed at 'D:\Pavel's map.vpk'", "Failed at '<path>'")]
        [Arguments(@"at Load() in D:\Some One\App\Tab.cs:line 5", "at Load() in Tab.cs:line 5")]
        [Arguments("See https://s2v.app/a and materials/b.vmat", "See https://s2v.app/a and materials/b.vmat")]
        public async Task IssueHidesFoldersInMessages(string message, string expected)
        {
            var url = ErrorReport.CreateIssueUrl(new InvalidDataException(message), @"C:\Users\Some One\broken.vpk");

            await Assert.That(HttpUtility.ParseQueryString(new Uri(url).Query)["logs"]).IsEqualTo($"System.IO.InvalidDataException: {expected}");
        }

        [Test]
        public async Task LongFileNameLeavesSpaceForTheException()
        {
            var url = ErrorReport.CreateIssueUrl(new InvalidDataException("Broken"), $"C:/{new string('日', 200)}.vpk");

            await Assert.That(url.Length).IsLessThanOrEqualTo(ErrorReport.LargestUrlLength);
            await Assert.That(HttpUtility.ParseQueryString(new Uri(url).Query)["logs"]).Contains("Broken");
        }

        [Test]
        public async Task LongIssueIsCutBetweenTwoCharacters()
        {
            var url = ErrorReport.CreateIssueUrl(new InvalidDataException(string.Concat(Enumerable.Repeat("😀", 5000))), null);

            await Assert.That(url.Length).IsLessThanOrEqualTo(ErrorReport.LargestUrlLength);
            await Assert.That(HttpUtility.ParseQueryString(new Uri(url).Query)["logs"]).EndsWith("😀");
        }
    }
}
