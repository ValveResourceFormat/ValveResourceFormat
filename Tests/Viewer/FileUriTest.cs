using System.Threading.Tasks;
using ValveResourceFormat.App.Platform;

namespace Tests.Viewer
{
    public class FileUriTest
    {
        [Test]
        [Arguments("file:///home/a%20b%2C%23%3F%25%C3%A9.vpk", "/home/a b,#?%é.vpk")]
        [Arguments("vpk:/home/a%20b.vpk:c", "vpk:/home/a%20b.vpk:c")]
        [Arguments("/home/file://a%20b.vpk", "/home/file://a%20b.vpk")]
        public async Task AddressOfAFileBecomesAPath(string argument, string expected)
        {
            await Assert.That(FileUri.ToPath(argument)).IsEqualTo(expected);
        }

        [Test]
        public async Task AddressOfAPathEscapesTheComma()
        {
            await Assert.That(FileUri.FromPath("/home/a b,#?%é.vpk")).IsEqualTo("file:///home/a%20b%2C%23%3F%25%C3%A9.vpk");
        }
    }
}
