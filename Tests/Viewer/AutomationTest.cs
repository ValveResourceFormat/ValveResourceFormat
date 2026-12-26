#if DEBUG
using System.Threading.Tasks;
using ValveResourceFormat.App.Configuration;

namespace Tests.Viewer
{
    public class AutomationTest
    {
        // The port belongs to the whole process, so no other test may run meanwhile
        [Test]
        [NotInParallel]
        [Arguments("a.vpk", null, "a.vpk")]
        [Arguments("--mcp|a.vpk", 13338, "a.vpk")]
        [Arguments("a.vpk|--mcp=1|b.vpk|--mcp=13360", 13360, "a.vpk|b.vpk")]
        [Arguments("--mcp=1|--mcp", 13338, "")]
        [Arguments("--mcp=+5", 5, "")]
        [Arguments("--mcp= 5", 5, "")]
        [Arguments("--MCP|--mcp:5|--mcp5", null, "--MCP|--mcp:5|--mcp5")]
        public async Task SwitchIsTakenOutOfTheArguments(string arguments, int? expectedPort, string expectedRest)
        {
            var args = arguments.Split('|');
            int? port;

            try
            {
                Automation.TakeSwitch(ref args);
                port = Automation.Port;
            }
            finally
            {
                typeof(Automation).GetProperty(nameof(Automation.Port))!.SetValue(null, null);
            }

            await Assert.That(port).IsEqualTo(expectedPort);
            await Assert.That(string.Join('|', args)).IsEqualTo(expectedRest);
        }
    }
}
#endif
