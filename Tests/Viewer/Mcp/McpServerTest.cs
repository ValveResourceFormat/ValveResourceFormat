#if DEBUG
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace Tests.Viewer
{
    public class McpServerTest
    {
        [Test]
        [Arguments("Host: example.com", HttpStatusCode.Forbidden)]
        [Arguments("Host: localhost.example.com", HttpStatusCode.Forbidden)]
        [Arguments("Host: localhost", HttpStatusCode.OK)]
        [Arguments("Origin: https://example.com", HttpStatusCode.Forbidden)]
        [Arguments("Origin: http://localhost.example.com", HttpStatusCode.Forbidden)]
        [Arguments("Origin: null", HttpStatusCode.Forbidden)]
        [Arguments("Origin: http://localhost:3000", HttpStatusCode.OK)]
        [Arguments("Origin: http://127.0.0.1", HttpStatusCode.OK)]
        public async Task OnlyThisComputerIsAnswered(string header, HttpStatusCode expected)
        {
            using var app = new TestMcpApp();

            var (status, _) = await app.Send("""{"id":1,"method":"tools/list"}""", headers: header);

            await Assert.That(status).IsEqualTo(expected);
        }

        private static bool CanListen(int port)
        {
            using var listener = new HttpListener();
            listener.Prefixes.Add($"http://127.0.0.1:{port}/");

            try
            {
                listener.Start();
                return true;
            }
            catch (HttpListenerException)
            {
                return false;
            }
        }

        [Test]
        public async Task ClosingEndsTheCallsAndFreesThePort()
        {
            using var app = new TestMcpApp();

            // Many windows take long to hide, and the script must not be aborted before the last one
            await app.Eval("App.Windows.AddRange(Enumerable.Repeat(App.Windows[0], 100_000));");

            // Only the end of the server stops the script before the timeout
            Task call = app.Eval("App.Closing.Close(); System.Threading.Thread.Sleep(60000);", timeout: 60);

            try
            {
                await call.WaitAsync(TimeSpan.FromSeconds(10));
            }
            catch (HttpRequestException)
            {
                // The connection can be gone before the reply is sent
            }

            var isPortFree = SpinWait.SpinUntil(() => CanListen(app.Port), TimeSpan.FromSeconds(10));
            await Task.Run(app.Join).WaitAsync(TimeSpan.FromSeconds(10));

            await Assert.That(isPortFree).IsTrue();
            await Assert.That(app.App.Closing.IsClosed).IsTrue();
        }
    }
}
#endif
