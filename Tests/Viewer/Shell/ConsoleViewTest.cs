using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using SDL;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Core;

namespace Tests.Viewer
{
    /// <summary>Test of the console, which can also show lines of tests that run meanwhile.</summary>
    public sealed class ConsoleViewTest : IDisposable
    {
        private readonly TestApp TestApp = new(new TestPlatform(), new Size(870, 600));

        public void Dispose() => TestApp.Dispose();

        /// <summary>Logs a message, and gets the text of the console.</summary>
        private string LogAndRead(string message)
        {
            Log.Warn(nameof(ConsoleViewTest), message);
            TestApp.Content.SetOutdated();
            TestApp.RunFrame();

            var rows = TestApp.FindEntry("Text", Role.TextField).GetRows(0, int.MaxValue);
            return string.Join('\n', rows.Select(static row => row.Text));
        }

        [Test]
        public async Task ClearedConsoleShowsOnlyLaterLines()
        {
            TestApp.ShowMainPage();
            var before = LogAndRead("first message");
            TestApp.Click("Console", SDLButton.SDL_BUTTON_RIGHT);
            TestApp.Click("Clear console");
            var after = LogAndRead("later\nmessage");

            await Assert.That(before).StartsWith("- Welcome").And.Contains($"[{nameof(ConsoleViewTest)}] first message");
            await Assert.That(after).StartsWith("[").And.Contains($"[{nameof(ConsoleViewTest)}] later\nmessage");
            await Assert.That(after).DoesNotContain("first message");
        }
    }
}
