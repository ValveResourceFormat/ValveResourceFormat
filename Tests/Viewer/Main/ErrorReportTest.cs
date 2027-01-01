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
        [Arguments("/home/Some One/broken.vpk", "broken.vpk")]
        [Arguments("vpk:C:/Users/Some One/a.vpk:maps/b.txt", "b.txt")]
        [Arguments("vpk:/Users/Some One/a.vpk:maps/b.txt", "b.txt")]
        [Arguments("steam:730/game/csgo/a.vpk", "steam:730/game/csgo/a.vpk")]
        [Arguments("vpk:steam:730/game/csgo/a.vpk:maps/b.txt", "vpk:steam:730/game/csgo/a.vpk:maps/b.txt")]
        [Arguments("vpk:steam:730/game/csgo_addons/some_one/a.vpk:maps/100%25.txt", "100%.txt")]
        [Arguments("steam:730/content/csgo_addons/some_one/a.vmdl", "a.vmdl")]
        [Arguments(@"steam:730\content\csgo_addons\some_one\a.vmdl", "a.vmdl")]
        [Arguments(null, "")]
        public async Task IssueNamesTheFileWithoutAFolderOfTheUser(string? context, string expected)
        {
            var path = context?.Replace('\\', Path.DirectorySeparatorChar);
            var url = ErrorReport.CreateIssueUrl(new InvalidDataException("Broken"), path);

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
        [Arguments("Could not find file '/home/Some One/a.txt'.", "Could not find file '<path>'.")]
        [Arguments("Access to the path '/Users/Dave O'Brien' is denied.", "Access to the path '<path>' is denied.")]
        [Arguments("Failed in vpk:/home/Some One/other.vpk:maps/b.txt", "Failed in vpk:<path>:maps/b.txt")]
        [Arguments("at Load() in /home/Some One/App/Tab.cs:line 5", "at Load() in Tab.cs:line 5")]
        [Arguments("See https://s2v.app/a and materials/b.vmat", "See https://s2v.app/a and materials/b.vmat")]
        [Arguments("Failed at ../a/b.vmat, materials/a (1)/b.vmat and 1 / 2", "Failed at ../a/b.vmat, materials/a (1)/b.vmat and 1 / 2")]
        public async Task IssueHidesFoldersInMessages(string message, string expected)
        {
            var error = new InvalidDataException(message.Replace('\\', Path.DirectorySeparatorChar));
            var path = Path.Join("C:", "Users", "Some One", "broken.vpk");
            var url = ErrorReport.CreateIssueUrl(error, path);

            await Assert.That(HttpUtility.ParseQueryString(new Uri(url).Query)["logs"]).IsEqualTo($"System.IO.InvalidDataException: {expected}");
        }

        [Test]
        [Arguments("Some One/missing.vpk", "Some One/missing.vpk", "missing.vpk")]
        [Arguments("/home/Some One/missing.vpk", "/home/Some One/missing.vpk", "missing.vpk")]
        [Arguments("vpk:Some One/a.vpk:maps/b.txt", "Some One/a.vpk", "<path>")]
        [Arguments("steam:730/game/csgo/missing.vpk", "steam:730/game/csgo/missing.vpk", "steam:730/game/csgo/missing.vpk")]
        public async Task IssueHidesTheFolderOfAPathAsGiven(string context, string path, string expected)
        {
            var url = ErrorReport.CreateIssueUrl(new FileNotFoundException($"File '{path}' does not exist."), context);

            await Assert.That(HttpUtility.ParseQueryString(new Uri(url).Query)["logs"]).IsEqualTo($"System.IO.FileNotFoundException: File '{expected}' does not exist.");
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
