#if DEBUG
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using ValveResourceFormat.App.Drawing;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.App.Shell;
using ValveResourceFormat.UI.Base;

namespace ValveResourceFormat.App.Mcp;

/// <summary>The tools exposed over <see cref="McpServer"/>, declared by <see cref="ToolAttribute"/>.</summary>
[SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable", Justification = "A call can still release the semaphore after the app has closed")]
internal sealed class McpTools
{
    private readonly Application App;
    private readonly Dictionary<string, Tool> Tools = [];

    // The state the tools drive is global, so calls run one at a time unless marked concurrent
    private readonly SemaphoreSlim CallLock = new(1, 1);

    public McpTools(Application app, UiThread uiThread)
    {
        App = app;

        var finder = new ControlFinder(app, uiThread);
        var tabFinder = new TabFinder(app, finder);
        var viewerFinder = new ViewerFinder(app, tabFinder, finder);
        var sceneObjects = new SceneObjects();

        AddTools(new AppTools(app, tabFinder));
        AddTools(new ControlTools(finder));
        AddTools(new EntityTools(viewerFinder, sceneObjects));
        AddTools(new EvalTool(app, tabFinder, viewerFinder));
        AddTools(new ImageTools());
        AddTools(new LayoutTools(finder));
        AddTools(new PackageTools(app, tabFinder));
        AddTools(new SceneTools(app, tabFinder, viewerFinder, sceneObjects));
        AddTools(new ShaderTools(app, viewerFinder));
        AddTools(new SidebarTools(app, tabFinder, viewerFinder, finder));
        AddTools(new StatsTools(viewerFinder));
        AddTools(new TabTools(app, tabFinder));
        AddTools(new TimeTools(app, viewerFinder));
        AddTools(new VideoTools(app, uiThread, viewerFinder));
        AddTools(new ViewTools(app, tabFinder, viewerFinder, sceneObjects, this));
        AddTools(new WindowTools(app, uiThread));
    }

    private void AddTools(object owner)
    {
        foreach (var method in owner.GetType().GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic))
        {
            if (method.GetCustomAttribute<ToolAttribute>() is { } info)
            {
                var tool = new Tool(owner, method, info);
                Tools.Add(tool.Name, tool);
            }
        }
    }

    public bool Has(string name) => Tools.ContainsKey(name);

    public IEnumerable<string> Names => Tools.Keys;

    /// <summary>Gets the names of the tools that work on a viewer, without those that take any tab.</summary>
    public List<string> GetNamesFor(GLBaseControl viewer)
        => [.. Tools.Values.Where(tool => tool.Info.Viewer?.IsInstanceOfType(viewer) == true).Select(static tool => tool.Name)];

    public JsonObject List() => new()
    {
        ["tools"] = new JsonArray([.. Tools.Values.Select(static tool => new JsonObject
        {
            ["name"] = tool.Name,
            ["description"] = tool.Info.Description,
            ["inputSchema"] = tool.Schema.DeepClone(),
        })]),
    };

    public async Task<JsonObject> Call(string name, JsonObject arguments, CancellationToken cancellationToken)
    {
        var tool = Tools[name];
        var locked = false;

        try
        {
            if (!tool.Info.Concurrent)
            {
                await CallLock.WaitAsync(cancellationToken).ConfigureAwait(false);
                locked = true;
            }

            var result = await Invoke(tool, arguments, cancellationToken).ConfigureAwait(false);

            if (result is ImageReply image)
            {
                return Reply(JsonSerializer.Serialize(image.Result, McpJson.Options), image: image.Jpeg);
            }

            return Reply(JsonSerializer.Serialize(result ?? new { }, McpJson.Options));
        }
        catch (OperationCanceledException)
        {
            return Reply("The call was cancelled.", isError: true);
        }
        catch (Exception e) when (e is ToolException or ArgumentException or TimeoutException or IOException or UnauthorizedAccessException)
        {
            Log.Info(nameof(McpTools), $"{name} failed: {e.Message}");
            return Reply(e.Message, isError: true);
        }
        catch (Exception e)
        {
            // A bug, reported to the caller rather than thrown at the transport
            Log.Error(nameof(McpTools), $"{name} failed unexpectedly: {e}");
            return Reply($"Unexpected {e.GetType().Name}: {e.Message}", isError: true);
        }
        finally
        {
            if (locked)
            {
                CallLock.Release();
            }
        }
    }

    /// <summary>Creates a tool result with a text item, followed by the image if there is one.</summary>
    private static JsonObject Reply(string text, bool isError = false, byte[]? image = null)
    {
        var content = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = text });

        if (image != null)
        {
            content.Add(new JsonObject { ["type"] = "image", ["data"] = JsonValue.Create(image), ["mimeType"] = "image/jpeg" });
        }

        var result = new JsonObject { ["content"] = content };

        if (isError)
        {
            result["isError"] = true;
        }

        return result;
    }

    /// <summary>Runs a tool on the UI thread, or on the calling thread for <see cref="Tool.RunsOnThreadPool"/>.</summary>
    private async Task<object?> Invoke(Tool tool, JsonObject arguments, CancellationToken cancellationToken)
    {
        var values = tool.ReadArguments(arguments, cancellationToken);

        if (!tool.RunsOnThreadPool)
        {
            return await App.OnUi(() => tool.Run(values), cancellationToken).ConfigureAwait(false);
        }

        var returned = tool.Run(values);

        if (returned is Task<object> task)
        {
            return await task.ConfigureAwait(false);
        }

        return returned;
    }
}
#endif
