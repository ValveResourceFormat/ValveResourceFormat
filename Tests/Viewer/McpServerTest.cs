#if DEBUG
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Source2Viewer.Mcp;
using Source2Viewer.UI.Base;

namespace Tests.Viewer
{
    public class McpServerTest
    {
        private const string Ping = """{"id":1,"method":"ping"}""";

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

        [Test]
        [Arguments("/", "POST", Ping, HttpStatusCode.NotFound, -32601)]
        [Arguments("/MCP", "POST", Ping, HttpStatusCode.NotFound, -32601)]
        [Arguments("/mcp", "POST", "", HttpStatusCode.BadRequest, -32700)]
        [Arguments("/mcp", "POST", """{"id":1,"id":2,"method":"ping"}""", HttpStatusCode.BadRequest, -32700)]
        [Arguments("/mcp", "POST", $"[{Ping}]", HttpStatusCode.BadRequest, -32600)]
        [Arguments("/mcp", "POST", """{"id":null,"method":"ping"}""", HttpStatusCode.BadRequest, -32600)]
        [Arguments("/mcp", "POST", """{"id":1}""", HttpStatusCode.BadRequest, -32600)]
        [Arguments("/mcp", "POST", """{"id":1,"method":5}""", HttpStatusCode.BadRequest, -32600)]
        [Arguments("/mcp", "POST", """{"id":1,"method":"ping","params":[]}""", HttpStatusCode.BadRequest, -32600)]
        [Arguments("/mcp", "POST", Ping, HttpStatusCode.NotFound, -32601)]
        [Arguments("/mcp", "POST", """{"id":1,"method":"tools/call"}""", HttpStatusCode.BadRequest, -32602)]
        [Arguments("/mcp", "POST", """{"id":1,"method":"tools/call","params":{"name":"Quit"}}""", HttpStatusCode.BadRequest, -32602)]
        [Arguments("/mcp", "POST", """{"id":1,"method":"tools/call","params":{"name":"quit","arguments":[]}}""", HttpStatusCode.BadRequest, -32602)]
        public async Task WrongRequestIsRefused(string path, string method, string body, HttpStatusCode expected, int code)
        {
            using var app = new TestMcpApp();

            var (status, reply) = await app.Send(body, method, path);

            await Assert.That(status).IsEqualTo(expected);
            await Assert.That((int)JsonNode.Parse(reply)!["error"]!["code"]!).IsEqualTo(code);
        }

        [Test]
        public async Task OnlyPostIsAllowed()
        {
            using var app = new TestMcpApp();
            using var client = new HttpClient();

            using var response = await client.GetAsync($"http://127.0.0.1:{app.Port}/mcp");

            await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.MethodNotAllowed);
            await Assert.That(string.Join(' ', response.Content.Headers.Allow)).IsEqualTo("POST");
            await Assert.That(await response.Content.ReadAsStringAsync()).IsEmpty();
        }

        [Test]
        public async Task StartIsLoggedWithTheAddress()
        {
            var since = Log.Count;
            using var app = new TestMcpApp();

            var expected = $"Automation server listening on http://127.0.0.1:{app.Port}/mcp";

            await Assert.That(Log.ReadFrom(since).Any(line => line.Category == Log.Category.INFO && line.Component == nameof(McpServer) && line.Message == expected)).IsTrue();
        }

        [Test]
        public async Task DiscoverDescribesTheServer()
        {
            using var app = new TestMcpApp();

            var (_, reply) = await app.Send("""{"id":1,"method":"server/discover"}""");
            var result = JsonNode.Parse(reply)!["result"]!;

            await Assert.That(result["supportedVersions"]!.ToJsonString()).IsEqualTo("""["2026-07-28"]""");
            await Assert.That(result["capabilities"]!.ToJsonString()).IsEqualTo("""{"tools":{}}""");
            await Assert.That((string)result["instructions"]!).StartsWith("Drives the Source 2 Viewer window.");
        }

        [Test]
        [Arguments("server/discover")]
        [Arguments("tools/list")]
        public async Task ClientsMayKeepWhatNeverChanges(string method)
        {
            using var app = new TestMcpApp();

            var (_, reply) = await app.Send($$"""{"id":1,"method":"{{method}}"}""");
            var result = JsonNode.Parse(reply)!["result"]!;

            await Assert.That((int)result["ttlMs"]!).IsEqualTo(int.MaxValue);
            await Assert.That((string)result["cacheScope"]!).IsEqualTo("public");
        }

        [Test]
        public async Task ErrorsNameWhatIsSupported()
        {
            using var app = new TestMcpApp();

            var (_, wrongVersion) = await app.Send(Ping, headers: "MCP-Protocol-Version: 2025-06-18");
            var (_, wrongTool) = await app.Send("""{"id":1,"method":"tools/call","params":{"name":"Quit"}}""");
            var (_, list) = await app.Send("""{"id":1,"method":"tools/list"}""");
            var names = JsonNode.Parse(list)!["result"]!["tools"]!.AsArray().Select(tool => (string?)tool!["name"]);

            await Assert.That(JsonNode.Parse(wrongVersion)!["error"]!["data"]!.ToJsonString()).IsEqualTo("""{"supported":["2026-07-28"],"requested":"2025-06-18"}""");
            await Assert.That((string)JsonNode.Parse(wrongTool)!["error"]!["message"]!).IsEqualTo($"Unknown tool 'Quit'. The tools are {string.Join(", ", names)}.");
        }

        [Test]
        [Arguments("MCP-Protocol-Version: 2025-06-18", -32022)]
        [Arguments("Mcp-Method: tools/list", -32020)]
        [Arguments("Mcp-Name: get_log", -32020)]
        [Arguments("Mcp-Name: get_status", null)]
        [Arguments("MCP-Protocol-Version: 2026-07-28", null)]
        public async Task HeadersHaveToMatch(string header, int? code)
        {
            using var app = new TestMcpApp();

            var (_, reply) = await app.Send("""{"id":1,"method":"tools/call","params":{"name":"get_status"}}""", headers: header);

            await Assert.That((int?)JsonNode.Parse(reply)!["error"]?["code"]).IsEqualTo(code);
        }

        [Test]
        [Arguments("1.0")]
        [Arguments("\"1\"")]
        [Arguments("12345678901234567890123")]
        public async Task IdComesBackAsItWasSent(string id)
        {
            using var app = new TestMcpApp();

            var (_, reply) = await app.Send($$"""{"id":{{id}},"method":"ping"}""");

            await Assert.That(JsonNode.Parse(reply)!["id"]!.ToJsonString()).IsEqualTo(id);
        }

        [Test]
        public async Task CallWithoutAnIdRunsNothing()
        {
            using var app = new TestMcpApp();

            var (status, reply) = await app.Send("""{"method":"tools/call","params":{"name":"eval","arguments":{"code":"State[\"Ran\"] = true;"}}}""");

            await Assert.That(status).IsEqualTo(HttpStatusCode.Accepted);
            await Assert.That(reply).IsEmpty();
            await Assert.That(await app.Eval("return State.Count;")).IsEqualTo("0");
        }

        [Test]
        public async Task CancelEndsTheCallWithThatId()
        {
            using var app = new TestMcpApp();
            using var free = new ManualResetEventSlim();

            app.App.UiQueue.Post(_ => free.Wait(), null);

            // The first call waits for the UI thread, and the second one for the first
            var first = app.Eval("State[\"First\"] = true;", id: 1);
            var second = app.Eval("State[\"Second\"] = true;", id: 2);
            await app.Cancel(second, 2);
            var isFirstWaiting = !first.IsCompleted;
            await app.Cancel(first, 1);

            await Assert.That(await second).IsEqualTo("ERROR The call was cancelled.");
            await Assert.That(isFirstWaiting).IsTrue();
            await Assert.That(await first).IsEqualTo("ERROR The call was cancelled.");

            free.Set();
            await Assert.That(await app.Eval("return State.Count;")).IsEqualTo("0");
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
            Task call = app.Eval("App.Close(); System.Threading.Thread.Sleep(60000);", timeout: 60);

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
            await Assert.That(app.App.IsClosed).IsTrue();
        }
    }
}
#endif
