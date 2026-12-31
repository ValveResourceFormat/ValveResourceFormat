using System.Threading.Tasks;
using ValveResourceFormat.App.Files;

namespace Tests.Viewer
{
    public class HumanReadableByteSizeFormatterTest
    {
        [Test]
        [Arguments(0, "0 B")]
        [Arguments(1023, "1023 B")]
        [Arguments(1025, "1 KiB")]
        [Arguments(1536, "1.5 KiB")]
        [Arguments(1_048_575, "1024 KiB")]
        [Arguments(5_000_000_000, "4.66 GiB")]
        [Arguments(long.MaxValue, "8 EiB")]
        public async Task SizeHasAtMostTwoDecimals(long size, string expected)
            => await Assert.That(HumanReadableByteSizeFormatter.Format(size)).IsEqualTo(expected);
    }
}
