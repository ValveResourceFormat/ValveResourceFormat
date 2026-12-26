using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using ValveResourceFormat.App.Files;
using Log = ValveResourceFormat.UI.Base.Log;

namespace Tests.Viewer
{
    public class GuiLoggerAdapterTest
    {
        [Test]
        [Arguments(LogLevel.Trace, "DEBUG text")]
        [Arguments(LogLevel.Debug, "DEBUG text")]
        [Arguments(LogLevel.Information, "INFO text")]
        [Arguments(LogLevel.Warning, "WARN text")]
        [Arguments(LogLevel.Error, "ERROR text")]
        [Arguments(LogLevel.Critical, "ERROR text")]
        [Arguments(LogLevel.None, "")]
        public async Task LevelBecomesCategory(LogLevel level, string expected)
        {
            var component = $"{nameof(LevelBecomesCategory)}{level}";

            Write(component, level);

            await Assert.That(ReadLines(component)).IsEqualTo(expected);
        }

        [Test]
        public async Task ExceptionFollowsAfterALineBreak()
        {
            var exception = new TimeZoneNotFoundException("reason");

            Write(nameof(ExceptionFollowsAfterALineBreak), LogLevel.Warning, exception);

            await Assert.That(ReadLines(nameof(ExceptionFollowsAfterALineBreak))).IsEqualTo($"WARN text\n{exception}");
        }

        private static void Write(string component, LogLevel level, Exception? exception = null)
            => new GuiLoggerAdapter(component).Log(level, default, "text", exception, static (state, _) => state);

        private static string ReadLines(string component)
        {
            var lines = Log.ReadFrom(0).Where(line => line.Component == component);
            return string.Join('\n', lines.Select(static line => $"{line.Category} {line.Message}"));
        }
    }
}
