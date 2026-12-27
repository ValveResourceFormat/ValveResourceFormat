using System.Runtime.Versioning;
using System.Threading.Tasks;
using TUnit.Core.Enums;
using ValveResourceFormat.App.Platform;

namespace Tests.Viewer
{
    /// <summary>Tests of the mouse and keyboard settings that Windows stores in units of its own.</summary>
    [RunOn(OS.Windows)]
    [SupportedOSPlatform("windows10.0.19041")]
    public class InputSettingsTest
    {
        [Test]
        [Arguments(0u, 250)]
        [Arguments(3u, 1000)]
        public async Task DelayOfAHeldKeyIsInQuartersOfASecond(uint setting, int milliseconds)
        {
            await Assert.That(WindowsPlatform.ToRepeatDelay(setting).TotalMilliseconds).IsEqualTo(milliseconds);
        }

        [Test]
        [Arguments(0u, 2.5)]
        [Arguments(31u, 30)]
        public async Task SpeedOfAHeldKeyIsARate(uint setting, double repeatsPerSecond)
        {
            await Assert.That(1 / WindowsPlatform.ToRepeatInterval(setting).TotalSeconds).IsEqualTo(repeatsPerSecond).Within(0.01);
        }

        [Test]
        public async Task WheelScrollsLinesOrAPage()
        {
            await Assert.That(WindowsPlatform.ToWheelLines(0)).IsEqualTo(0);
            await Assert.That(WindowsPlatform.ToWheelLines(3)).IsEqualTo(3);

            // WHEEL_PAGESCROLL
            await Assert.That(WindowsPlatform.ToWheelLines(uint.MaxValue)).IsNull();
        }
    }
}
