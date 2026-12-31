using System.IO;
using System.Threading.Tasks;
using ValveResourceFormat.App.Files;

namespace Tests.Viewer
{
    public class LinkedFileTest
    {
        [Test]
        [Arguments(@"vpk://server/share/a.vpk:b")]
        [Arguments(@"VPK:\\server\share\a.vpk:b")]
        [Arguments(@"vpk:/\server/share/a.vpk:b")]
        [Arguments(@"vpk:%5C%5Cserver/share/a.vpk:b")]
        [Arguments(@"vpk:\\?\UNC\server\share\a.vpk:b")]
        [Arguments(@"vpk:\??\UNC\server\share\a.vpk:b")]
        [Arguments(@"vpk:%5C%3F%3F%5CUNC%5Cserver%5Cshare%5Ca.vpk:b")]
        [Arguments(@"vpk://server/share/a.vpk")]
        public async Task LinkNeverReachesTheNetwork(string link)
        {
            var error = await Assert.That(() => LinkedFile.Parse(link)).Throws<FileNotFoundException>();

            // A missing file has the same type, but only after a look at the path
            await Assert.That(error!.Message).StartsWith("Network and device paths");
        }

        [Test]
        [Arguments("C:/missing/a.vpk", "C:/missing/a.vpk")]
        [Arguments("C:/missing/", "C:/missing/")]
        [Arguments("missing.txt", "missing.txt")]
        [Arguments("", "")]
        [Arguments("vpk:C:/missing/a.vpk:b.txt", "C:/missing/a.vpk")]
        public async Task ErrorNamesAMissingFileAsGiven(string path, string named)
        {
            var error = await Assert.That(() => LinkedFile.Parse(path)).Throws<FileNotFoundException>();

            await Assert.That(error!.Message).IsEqualTo($"File '{named}' does not exist.");
        }
    }
}
