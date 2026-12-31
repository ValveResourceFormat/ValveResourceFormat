#if DEBUG
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime;
using System.Runtime.Loader;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using ValveResourceFormat.App.Drawing;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.App.Viewers;

namespace ValveResourceFormat.App.Mcp;

/// <summary>Tool that runs C# scripts inside of the viewer.</summary>
internal sealed class EvalTool(Application app, TabFinder tabFinder, ViewerFinder viewerFinder)
{
    private const int EvalResultLimit = 50_000;

    private static readonly TimeSpan EvalAbortGrace = TimeSpan.FromSeconds(3);

    /// <summary>Values that scripts keep between calls.</summary>
    private readonly Dictionary<string, object> EvalState = [];

    /// <summary>Creates the JSON options for a returned object. Cached options would keep the script assembly loaded.</summary>
    private static JsonSerializerOptions CreateEvalJson() => new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        IncludeFields = true,
        NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseLower) },
    };

    [Tool("Compile and run C# statements in the viewer process, with access to private members. The script is a method body, with type declarations allowed after the statements: `return` a value to get it back as JSON with snake_case names, and `await` does not work. Parameters of the script: App, Tab, FileViewer (the tab's IViewer, typed) and GuiContext (all null when there is nothing), Viewer (the tab's GL viewer, typed, may be null), Renderer and Scene (null unless a 3D viewer), TabById(int) (another tab, whose GL viewer TabFinder.GetViewer(tab) returns), and State, a Dictionary<string, object> that lasts between calls. State keeps a closed tab in memory, so put ids or a WeakReference there. Runs on the viewer thread with the OpenGL context, between two frames, or on the UI thread when there is no viewer or 'ui' is true. Waits for a loading tab, unless 'ui' is true. Prefer the other tools for what they cover.")]
    private async Task<object> Eval(
        [Description("C# statements, optionally led by using directives.")] string? code = null,
        [Description("Absolute path of a file with the statements, instead of 'code'.")] string? path = null,
        [Description("Tab id for Tab and Viewer. Defaults to the active tab.")] int? tab = null,
        [Description("Run on the UI thread instead of the GL thread. Required to create or show a window.")] bool ui = false,
        [Description("Seconds before the script is aborted.")][Range(1, 300)] int timeout = 10,
        CancellationToken cancellationToken = default)
    {
        if ((code == null) == (path == null))
        {
            throw new ArgumentException("Pass exactly one of 'code' and 'path'.");
        }

        var fileName = "eval.cs";

        if (path != null)
        {
            code = await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false);
            fileName = Path.GetFileName(path);
        }

        // Wait for the UI thread also without a tab, because its start loads the assemblies that scripts import
        var target = await app.OnUi(() => tab == null ? app.ActiveTab : tabFinder.Find(tab), cancellationToken).ConfigureAwait(false);
        GLBaseControl? viewer = null;
        IViewer? fileViewer = null;
        VrfGuiContext? guiContext = null;

        if (target != null)
        {
            if (!ui)
            {
                await viewerFinder.WaitForLoad(target, cancellationToken).ConfigureAwait(false);
            }

            (viewer, fileViewer, guiContext) = await app.OnUi(() => (TabFinder.GetViewer(target), target.Viewer, target.Context), cancellationToken).ConfigureAwait(false);
        }

        var renderer = (viewer as GLSceneViewer)?.Renderer;
        Func<int, Tab?> tabById = tabFinder.FindForScript;
        object?[] arguments = [app, target, viewer, fileViewer, guiContext, renderer, renderer?.Scene, tabById, EvalState];

        var context = new AssemblyLoadContext("eval", isCollectible: true);

        try
        {
            var method = ScriptCompiler.Compile(context, code!, fileName, viewer, fileViewer, cancellationToken);
            var wait = TimeSpan.FromSeconds(timeout) + EvalAbortGrace;

            if (viewer == null || ui)
            {
                return await UiCalls.LimitWait(token => app.UiQueue.Run(() => ExecuteScript(method, arguments, timeout, token), token), cancellationToken, wait).ConfigureAwait(false);
            }

            return await UiCalls.LimitWait(token => viewerFinder.Run(target!, viewer, () => ExecuteScript(method, arguments, timeout, token), token), cancellationToken, wait,
                "The script could not be aborted, probably a loop in a catch or finally block. Kill the viewer process and start it again, because quit cannot close it.").ConfigureAwait(false);
        }
        finally
        {
            context.Unload();
        }
    }

    /// <summary>Runs a script and serializes the result on the calling thread, so the timeout covers both.</summary>
    /// <param name="method">Method of the script.</param>
    /// <param name="arguments">Arguments of the script.</param>
    /// <param name="timeout">Seconds before the script is aborted.</param>
    /// <param name="cancellationToken">Token of the task that runs the script. Any other one would make a cancelled task a failed one.</param>
    private static JsonElement ExecuteScript(MethodInfo method, object?[] arguments, int timeout, CancellationToken cancellationToken)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(TimeSpan.FromSeconds(timeout));

        var result = default(JsonElement);

        try
        {
#pragma warning disable SYSLIB0046 // ControlledExecution is the only way to stop a script that never returns
            ControlledExecution.Run(() => result = InvokeScript(method, arguments, limit.Token), limit.Token);
#pragma warning restore SYSLIB0046
        }
        catch (Exception) when (limit.IsCancellationRequested)
        {
            // An aborted script can throw anything from a catch or finally block
            cancellationToken.ThrowIfCancellationRequested();
            throw new ToolException(string.Create(CultureInfo.InvariantCulture, $"The script was aborted after {timeout}s, so viewer state may be inconsistent. Do less work per call or raise 'timeout'."));
        }

        return result;
    }

    private static JsonElement InvokeScript(MethodInfo method, object?[] arguments, CancellationToken abort)
    {
        object? returned;

        try
        {
            returned = method.Invoke(null, BindingFlags.DoNotWrapExceptions, null, arguments, null);
        }
        catch (Exception e) when (!abort.IsCancellationRequested)
        {
            throw new ToolException(DescribeScriptFailure(e));
        }

        JsonElement element;

        try
        {
            element = JsonSerializer.SerializeToElement(returned, CreateEvalJson());
        }
        catch (Exception e) when (!abort.IsCancellationRequested)
        {
            // A cycle's message spells out the whole path into the object
            var reason = ToolException.Describe(e);
            var shortReason = reason[..Math.Min(reason.Length, 1000)];
            throw new ToolException($"The result cannot be serialized: {shortReason} Return an anonymous object with the fields you need.");
        }

        var length = element.GetRawText().Length;

        if (length > EvalResultLimit)
        {
            throw new ToolException(string.Create(CultureInfo.InvariantCulture, $"The result is {length} characters, over the limit of {EvalResultLimit}. Return an anonymous object with the fields you need."));
        }

        return element;
    }

    /// <summary>Formats the exception, with the stack trace cut below the script.</summary>
    private static string DescribeScriptFailure(Exception exception)
    {
        var text = exception.ToString();
        var scriptEntry = text.LastIndexOf("EvalScript.Run(", StringComparison.Ordinal);

        if (scriptEntry >= 0)
        {
            var lineLength = text.AsSpan(scriptEntry).IndexOf('\n');
            text = text[..(scriptEntry + lineLength)];
        }

        var shortText = text[..Math.Min(text.Length, EvalResultLimit)];

        return $"The script threw {shortText}";
    }
}
#endif
