#if DEBUG
using System.Drawing;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Source2Viewer.Main;
using Source2Viewer.Mcp;
using Source2Viewer.Platform;
using Source2Viewer.Shell;

namespace Tests.Viewer
{
    /// <summary>An app without a window that runs its UI thread and answers MCP requests.</summary>
    internal sealed class TestMcpApp : IDisposable
    {
        private readonly PlatformWindow window = new(1, 1);
        private readonly UiThread uiThread;
        private readonly HttpClient client = new();

        public App App { get; } = new(new TestPlatform());

        public int Port { get; }

        public TestMcpApp()
        {
            SetSize(new Size(765, 464));
            App.Windows.Add(new AppWindow(App, window));
            uiThread = new UiThread(App);
            Port = StartServer();
            uiThread.Start();
        }

        private int StartServer()
        {
            while (true)
            {
                var port = FindFreePort();

                try
                {
                    new McpServer(App, uiThread, port).Start();
                    return port;
                }
                catch (HttpListenerException)
                {
                    // Something else took the port meanwhile
                }
            }
        }

        private static int FindFreePort()
        {
            using var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            return ((IPEndPoint)listener.LocalEndpoint).Port;
        }

        public void SetSize(Size size) => window.RequestFrame(size, 1);

        /// <summary>Waits until the app has closed.</summary>
        public void Join() => uiThread.Join();

        /// <summary>Sends a request as it is, with headers such as <c>Origin: null</c>.</summary>
        public async Task<(HttpStatusCode Status, string Body)> Send(string body, string method = "POST", string path = "/mcp", params string[] headers)
        {
            using var request = new HttpRequestMessage(new HttpMethod(method), $"http://127.0.0.1:{Port}{path}")
            {
                Content = new StringContent(body, Encoding.UTF8),
            };

            foreach (var header in headers)
            {
                var colon = header.IndexOf(':', StringComparison.Ordinal);
                request.Headers.Add(header[..colon], header[(colon + 1)..].Trim());
            }

            using var response = await client.SendAsync(request);
            return (response.StatusCode, await response.Content.ReadAsStringAsync());
        }

        /// <summary>Calls a tool and returns its whole result.</summary>
        public async Task<JsonObject> CallForResult(string tool, JsonObject? arguments = null, int id = 1)
        {
            var request = new JsonObject
            {
                ["id"] = id,
                ["method"] = "tools/call",
                ["params"] = new JsonObject { ["name"] = tool, ["arguments"] = arguments },
            };

            var (_, body) = await Send(request.ToJsonString());
            return (JsonObject)JsonNode.Parse(body)!["result"]!;
        }

        /// <summary>Calls a tool and returns the text of its reply, with "ERROR " in front of a failure.</summary>
        public async Task<string> Call(string tool, JsonObject? arguments = null, int id = 1)
        {
            var result = await CallForResult(tool, arguments, id);
            var text = (string)result["content"]![0]!["text"]!;
            return result.ContainsKey("isError") ? $"ERROR {text}" : text;
        }

        /// <summary>Runs a script and returns the text of the reply.</summary>
        public Task<string> Eval(string code, int timeout = 10, int id = 1)
            => Call("eval", new JsonObject { ["code"] = code, ["timeout"] = timeout }, id);

        /// <summary>Cancels a call and waits until it has answered.</summary>
        public async Task Cancel(Task call, int id)
        {
            // A cancel that arrives before its call does nothing
            while (!call.IsCompleted)
            {
                await Send($$$"""{"method":"notifications/cancelled","params":{"requestId":{{{id}}}}}""");
                await Task.Delay(10);
            }
        }

        public void Dispose()
        {
            App.UiQueue.Post(_ => App.Close(), null);
            Join();
            client.Dispose();
            window.Dispose();
        }
    }
}
#endif
