#if DEBUG
using System.Drawing;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using ValvePak;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.App.Mcp;

namespace Tests.Viewer
{
    /// <summary>App without a native window, with a running UI thread and MCP server.</summary>
    internal sealed class TestMcpApp : IDisposable
    {
        private readonly TestApp TestApp;
        private readonly HttpClient Client = new();

        public Application App => TestApp.App;

        public int Port { get; }

        /// <param name="loadViewer">Method that loads files, or null for the one of the app.</param>
        public TestMcpApp(Func<VrfGuiContext, CancellationToken, Task<IViewer>>? loadViewer = null)
        {
            TestApp = new TestApp(new TestPlatform(), new Size(765, 464), loadViewer);
            Port = StartServer();
            TestApp.UiThread.Start();
        }

        private int StartServer()
        {
            while (true)
            {
                var port = FindFreePort();

                try
                {
                    new McpServer(App, TestApp.UiThread, port).Start();
                    return port;
                }
                catch (HttpListenerException)
                {
                    // Another listener took the port in the meantime
                }
            }
        }

        private static int FindFreePort()
        {
            using var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            return ((IPEndPoint)listener.LocalEndpoint).Port;
        }

        /// <summary>Waits until the app has closed.</summary>
        public void Join() => TestApp.UiThread.Join();

        /// <summary>Sends a raw request, with headers such as <c>Origin: null</c>.</summary>
        public async Task<(HttpStatusCode Status, string Body)> Send(string body, string path = "/mcp", params string[] headers)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, $"http://127.0.0.1:{Port}{path}")
            {
                Content = new StringContent(body, Encoding.UTF8),
            };

            foreach (var header in headers)
            {
                var colon = header.IndexOf(':', StringComparison.Ordinal);
                request.Headers.Add(header[..colon], header[(colon + 1)..].Trim());
            }

            using var response = await Client.SendAsync(request);
            return (response.StatusCode, await response.Content.ReadAsStringAsync());
        }

        /// <summary>Calls a tool, and returns the text of the reply or error.</summary>
        /// <param name="name">Name of the tool.</param>
        /// <param name="arguments">Arguments in snake case.</param>
        /// <param name="id">Id of the request, for a cancel.</param>
        public async Task<string> Call(string name, JsonObject arguments, int id = 1)
        {
            var request = new JsonObject
            {
                ["id"] = id,
                ["method"] = "tools/call",
                ["params"] = new JsonObject { ["name"] = name, ["arguments"] = arguments },
            };

            var (_, body) = await Send(request.ToJsonString());
            return (string)JsonNode.Parse(body)!["result"]!["content"]![0]!["text"]!;
        }

        /// <summary>Runs a script, and waits for the reply.</summary>
        public Task Eval(string code, int timeout = 10) => Call("eval", new JsonObject { ["code"] = code, ["timeout"] = timeout });

        public void Dispose()
        {
            TestApp.Post(App.Closing.Close);
            Join();
            Client.Dispose();
            TestApp.Dispose();
        }
    }
}
#endif
