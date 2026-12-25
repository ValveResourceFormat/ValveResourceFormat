#if DEBUG
using System.Collections.Concurrent;
using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Source2Viewer.Main;
using Source2Viewer.Shell;
using Source2Viewer.UI.Base;

namespace Source2Viewer.Mcp;

/// <summary>
/// Opt-in automation endpoint, enabled with <c>--mcp</c>. It serves one loopback HTTP endpoint that
/// speaks the MCP revision in <see cref="ProtocolVersion"/> over JSON-RPC 2.0. That revision has no
/// handshake. Every request carries its protocol version, so the server keeps nothing between calls.
/// </summary>
/// <remarks>
/// There is deliberately no sandbox. The tools can open any file that the user can open in the UI,
/// and eval runs arbitrary code in the viewer process.
/// This local developer feature listens only when the command line asks for it.
/// </remarks>
internal sealed class McpServer : IDisposable
{
    private const string ProtocolVersion = "2026-07-28";
    private const string Meta = "io.modelcontextprotocol/";

    private const string Instructions = """
        Drives the Source 2 Viewer window.
        A successful call replies with compact JSON that omits null, empty and default fields. A failed call replies with plain text and isError.
        Positions are [x, y, z] in world units. Angles are [pitch, yaw, roll] in degrees, with pitch positive downwards.
        'tab' defaults to the active tab, which the user can switch, so pass the id from open_file or get_status. A call waits for a tab that is still loading.
        For repeatable screenshots, pause, then step exact amounts of time. To replay a scene from its start, pause, then reload_tab: a tab loaded while paused holds at time zero until stepped. Auto exposure can still differ by a level between runs, so for pixel-exact comparisons also set the Exposure slider.
        """;

    private readonly HttpListener Listener = new();
    private readonly McpTools Tools;
    private readonly CancellationToken Stopping;
    private readonly int Port;
    private readonly ConcurrentDictionary<string, CancellationTokenSource> Running = new();

    public McpServer(App app, UiThread uiThread, int port)
    {
        Tools = new McpTools(app, uiThread);
        Stopping = app.Stopping;
        Port = port;
        Listener.Prefixes.Add($"http://127.0.0.1:{port}/");
    }

    /// <summary>Answers requests from now on, until the app closes. Throws a <see cref="HttpListenerException"/> when the port is taken.</summary>
    public void Start()
    {
        Listener.Start();
        Stopping.Register(Dispose);
#pragma warning disable RS0030 // The server runs beside the UI and has no JobOwner
        Task.Run(AcceptLoop);
#pragma warning restore RS0030

        Log.Info(nameof(McpServer), $"Automation server listening on http://127.0.0.1:{Port}/mcp");
    }

    public void Dispose()
    {
        Listener.Close();
        Tools.Dispose();
    }

    private async Task AcceptLoop()
    {
        while (Listener.IsListening)
        {
            HttpListenerContext context;

            try
            {
                context = await Listener.GetContextAsync().ConfigureAwait(false);
            }
            catch (Exception e) when (e is HttpListenerException or ObjectDisposedException)
            {
                return;
            }

            StartResponse(context);
        }
    }

    /// <summary>Begins to answer a request, without holding up the next one. Nobody awaits <see cref="Respond"/>, because it logs its own failure.</summary>
#pragma warning disable RS0030 // The server runs beside the UI and has no JobOwner
    private void StartResponse(HttpListenerContext context) => Task.Run(() => Respond(context));
#pragma warning restore RS0030

    private async Task Respond(HttpListenerContext context)
    {
        var response = context.Response;

        try
        {
            var (status, body) = await Handle(context.Request).ConfigureAwait(false);
            response.StatusCode = status;

            if (status == 405)
            {
                response.AddHeader("Allow", "POST");
            }

            if (body != null)
            {
                response.ContentType = "application/json";
                await JsonSerializer.SerializeAsync(response.OutputStream, body, McpJson.Options).ConfigureAwait(false);
            }

            response.Close();
        }
#pragma warning disable CA1031 // A failure answering one request must not take the server down
        catch (Exception e)
#pragma warning restore CA1031
        {
            Log.Error(nameof(McpServer), $"Failed to answer a request: {e}");
            response.Abort();
        }
    }

    private async Task<(int Status, JsonNode? Body)> Handle(HttpListenerRequest request)
    {
        if (request.Url?.AbsolutePath != "/mcp")
        {
            return (404, Error(null, -32601, "The only endpoint is POST /mcp."));
        }

        if (request.HttpMethod != "POST")
        {
            return (405, null);
        }

        if (!IsLoopback(request))
        {
            return (403, Error(null, -32600, "The server accepts only loopback hosts and origins."));
        }

        JsonObject? rpc;

        try
        {
            rpc = await JsonNode.ParseAsync(request.InputStream, documentOptions: new JsonDocumentOptions { AllowDuplicateProperties = false }).ConfigureAwait(false) as JsonObject;
        }
        catch (JsonException)
        {
            return (400, Error(null, -32700, "Parse error"));
        }

        if (rpc == null)
        {
            return (400, Error(null, -32600, "Expected a single JSON-RPC request object."));
        }

        var id = rpc["id"]?.DeepClone();

        // Without an id the message is a notification
        if (rpc.ContainsKey("id") && id?.GetValueKind() is not (JsonValueKind.String or JsonValueKind.Number))
        {
            return (400, Error(null, -32600, "'id' must be a string or a number."));
        }

        try
        {
            return await Handle(request, rpc, id).ConfigureAwait(false);
        }
        catch (InvalidOperationException e)
        {
            // A member of the request has the wrong JSON type
            return (400, Error(id, -32600, $"Invalid request: {e.Message}"));
        }
    }

    private async Task<(int Status, JsonNode? Body)> Handle(HttpListenerRequest request, JsonObject rpc, JsonNode? id)
    {
        var method = (string?)rpc["method"];
        var parameters = rpc["params"] as JsonObject;

        if (method == null)
        {
            return (400, Error(id, -32600, "Expected a single JSON-RPC request object."));
        }

        if (parameters == null && rpc["params"] != null)
        {
            return (400, Error(id, -32600, "'params' must be an object."));
        }

        if (id == null)
        {
            if (method == "notifications/cancelled")
            {
                await Cancel(parameters?["requestId"]).ConfigureAwait(false);
            }

            return (202, null);
        }

        // A plain script may leave out the protocol metadata and headers, and then speaks this server's revision
        var metaVersion = (string?)parameters?["_meta"]?[Meta + "protocolVersion"];
        var version = metaVersion ?? request.Headers["MCP-Protocol-Version"] ?? ProtocolVersion;
        var toolName = method == "tools/call" ? (string?)parameters?["name"] : null;

        if (CheckHeaders(request, method, version, toolName) is { } mismatch)
        {
            return (400, Error(id, -32020, mismatch));
        }

        if (version != ProtocolVersion)
        {
            var versions = new JsonObject
            {
                ["supported"] = new JsonArray(ProtocolVersion),
                ["requested"] = version,
            };

            return (400, Error(id, -32022, $"Unsupported protocol version. This server speaks only MCP {ProtocolVersion}.", versions));
        }

        return method switch
        {
            "server/discover" => (200, Result(id, Cacheable(new JsonObject
            {
                ["supportedVersions"] = new JsonArray(ProtocolVersion),
                ["capabilities"] = new JsonObject { ["tools"] = new JsonObject() },
                ["instructions"] = Instructions,
            }))),
            "tools/list" => (200, Result(id, Cacheable(Tools.List()))),
            "tools/call" when toolName == null => (400, Error(id, -32602, "tools/call needs 'name'.")),
            "tools/call" when !Tools.Has(toolName) => (400, Error(id, -32602, $"Unknown tool '{toolName}'. The tools are {string.Join(", ", Tools.Names)}.")),
            "tools/call" when parameters?["arguments"] is not (null or JsonObject) => (400, Error(id, -32602, "'arguments' must be an object.")),
            "tools/call" => (200, Result(id, await Call(toolName, parameters?["arguments"] as JsonObject ?? [], id).ConfigureAwait(false))),
            _ => (404, Error(id, -32601, $"Method not found: {method}")),
        };
    }

    /// <summary>Rejects non-loopback hosts and origins, so a browser page cannot drive the viewer through DNS rebinding.</summary>
    private static bool IsLoopback(HttpListenerRequest request)
    {
        if (request.Url?.IsLoopback != true)
        {
            return false;
        }

        var origin = request.Headers["Origin"];

        if (origin == null)
        {
            return true;
        }

        return Uri.TryCreate(origin, UriKind.Absolute, out var uri) && uri.IsLoopback;
    }

    /// <summary>
    /// Compares the version, method and tool name in the body with their copies in the headers. A header that
    /// is sent must match, so that an intermediary that routes on a header and this server that acts on the
    /// body agree. Without the header, nothing routes on it.
    /// </summary>
    /// <returns>Error that names the header that differs, or null.</returns>
    private static string? CheckHeaders(HttpListenerRequest request, string method, string version, string? toolName)
    {
        if (request.Headers["MCP-Protocol-Version"] is { } headerVersion && headerVersion != version)
        {
            return "MCP-Protocol-Version header does not match params._meta.";
        }

        if (request.Headers["Mcp-Method"] is { } headerMethod && headerMethod != method)
        {
            return "Mcp-Method header does not match the method.";
        }

        if (toolName != null && request.Headers["Mcp-Name"] is { } headerName && headerName != toolName)
        {
            return "Mcp-Name header does not match the tool name.";
        }

        return null;
    }

    private async Task Cancel(JsonNode? requestId)
    {
        if (requestId == null || !Running.TryGetValue(requestId.ToJsonString(), out var call))
        {
            return;
        }

        try
        {
            await call.CancelAsync().ConfigureAwait(false);
        }
        catch (ObjectDisposedException)
        {
            // The call finished in the meantime
        }
    }

    private async Task<JsonObject> Call(string name, JsonObject arguments, JsonNode id)
    {
        using var call = CancellationTokenSource.CreateLinkedTokenSource(Stopping);
        var key = id.ToJsonString();

        // Ids are unique only per client, so a cancel request cannot reach a second running call with the same id
        var cancellable = Running.TryAdd(key, call);

        try
        {
            return await Tools.Call(name, arguments, call.Token).ConfigureAwait(false);
        }
        finally
        {
            if (cancellable)
            {
                Running.TryRemove(key, out _);
            }
        }
    }

    /// <summary>Marks a result as the same for every caller for as long as the server runs.</summary>
    private static JsonObject Cacheable(JsonObject result)
    {
        result["ttlMs"] = int.MaxValue;
        result["cacheScope"] = "public";
        return result;
    }

    private static JsonObject Result(JsonNode id, JsonObject result)
    {
        result["resultType"] = "complete";
        result["_meta"] = new JsonObject
        {
            [Meta + "serverInfo"] = new JsonObject
            {
                ["name"] = "source2viewer",
                ["version"] = Program.ProductVersion,
            },
        };

        return new JsonObject
        {
            ["jsonrpc"] = "2.0",
            ["id"] = id,
            ["result"] = result,
        };
    }

    private static JsonObject Error(JsonNode? id, int code, string message, JsonNode? data = null)
    {
        var error = new JsonObject
        {
            ["code"] = code,
            ["message"] = message,
        };

        if (data != null)
        {
            error["data"] = data;
        }

        return new JsonObject
        {
            ["jsonrpc"] = "2.0",
            ["id"] = id,
            ["error"] = error,
        };
    }
}
#endif
