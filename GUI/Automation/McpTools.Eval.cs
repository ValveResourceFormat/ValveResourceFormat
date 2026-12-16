#if DEBUG
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Metadata;
using System.Runtime;
using System.Runtime.Loader;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using GUI.Types.Exporter;
using GUI.Types.GLViewers;
using GUI.Types.Viewers;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Emit;

namespace GUI.Automation;

internal sealed partial class McpTools
{
    private const int EvalResultLimit = 50_000;
    private const int EvalErrorLimit = 5;

    private static readonly TimeSpan EvalAbortGrace = TimeSpan.FromSeconds(3);

    /// <summary>The binder flag that makes the compiler skip all accessibility checks.</summary>
    private const uint IgnoreAccessibility = 1u << 22;

    private static readonly PropertyInfo TopLevelBinderFlags = typeof(CSharpCompilationOptions).GetProperty("TopLevelBinderFlags", BindingFlags.Instance | BindingFlags.NonPublic)!;

    /// <summary>Values that scripts keep between calls.</summary>
    private static readonly Dictionary<string, object> EvalState = [];

    /// <summary>Reply options for a returned object. Cached options would keep the script assembly loaded.</summary>
    private static JsonSerializerOptions CreateEvalJson() => new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        IncludeFields = true,
        NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseLower) },
    };

    [Tool("Compile and run C# statements in the viewer process, with access to private members. The script is a method body, with type declarations allowed after the statements: `return` a value to get it back as JSON with snake_case names, and `await` does not work. Parameters of the script: MainForm, Tab, FileViewer (the tab's IViewer, typed, with the Resource of a resource tab in its 'resource' field) and GuiContext (both null on the console tab), Viewer (the tab's GL viewer, typed, may be null), Renderer and Scene (null unless a 3D viewer), TabById(int) (the TabPage of another tab, whose GL viewer is GLBaseControl.FindHostedIn(page)), and State, a Dictionary<string, object> that lasts between calls. Runs on the GL thread with the viewer's context, or on the UI thread when there is no viewer or 'ui' is true. Prefer the other tools for what they cover.")]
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

        var (page, viewer) = await ResolveEvalTab(tab, cancellationToken).ConfigureAwait(false);
        var data = page.Tag as ExportData;
        var fileViewer = data?.DisposableContents as IViewer;
        var sceneViewer = viewer as GLSceneViewer;
        Func<int, TabPage?> tabById = TabIds.Find;
        object?[] arguments = [Program.MainForm, page, viewer, fileViewer, data?.VrfGuiContext, sceneViewer?.Renderer, sceneViewer?.Scene, tabById, EvalState];

        var context = new AssemblyLoadContext("eval", isCollectible: true);

        try
        {
            var method = Compile(context, code!, fileName, viewer, fileViewer, cancellationToken);

            return await RunScript(method, arguments, viewer, ui, timeout, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            context.Unload();
        }
    }

    /// <summary>The tab a script sees and the viewer in it, once the tab has loaded.</summary>
    private async Task<(TabPage Page, GLBaseControl? Viewer)> ResolveEvalTab(int? tabId, CancellationToken cancellationToken)
    {
        while (true)
        {
            TabPage? page = null;
            GLBaseControl? viewer = null;

            var loading = await OnUi<Task?>(() =>
            {
                page = ResolveTab(tabId);

                if (page.Tag is ExportData { Loaded: { IsCompleted: false } loaded })
                {
                    return loaded;
                }

                viewer = GLBaseControl.FindHostedIn(page);
                return null;
            }, cancellationToken).ConfigureAwait(false);

            if (loading == null)
            {
                return (page!, viewer);
            }

            await WaitForLoad(loading, cancellationToken).ConfigureAwait(false);
        }
    }

    private static async Task<object> RunScript(MethodInfo method, object?[] arguments, GLBaseControl? viewer, bool ui, int timeout, CancellationToken cancellationToken)
    {
        var wait = TimeSpan.FromSeconds(timeout) + EvalAbortGrace;

        // A cancellation aborts the script, and the call must not end before the script does
        if (viewer == null || ui)
        {
            return await OnUi(() => ExecuteScript(method, arguments, timeout, cancellationToken), CancellationToken.None, wait).ConfigureAwait(false);
        }

        try
        {
            return await WithGl(viewer, () => ExecuteScript(method, arguments, timeout, cancellationToken), cancellationToken).WaitAsync(wait, CancellationToken.None).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            throw new ToolException("The script could not be aborted, probably a loop in a catch or finally block. Kill the viewer process and start it again, because quit cannot close it.");
        }
    }

    /// <summary>Runs a script and serializes its result on the calling thread, so the timeout covers both.</summary>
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
#pragma warning disable CA1031 // An aborted script can throw anything from a catch or finally block
        catch (Exception) when (limit.IsCancellationRequested)
#pragma warning restore CA1031
        {
            cancellationToken.ThrowIfCancellationRequested();
            throw new ToolException(string.Create(CultureInfo.InvariantCulture, $"The script was aborted after {timeout}s, so viewer state may be inconsistent. Do less work per call or raise 'timeout'."));
        }

        return result;
    }

    private static JsonElement InvokeScript(MethodInfo method, object?[] arguments, CancellationToken abort)
    {
        object? returned;

#pragma warning disable CA1031 // A script can throw anything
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
            var reason = DescribeException(e);
            var shortReason = reason[..Math.Min(reason.Length, 1000)];
            throw new ToolException($"The result cannot be serialized: {shortReason} Return an anonymous object with the fields you need.");
        }
#pragma warning restore CA1031

        var length = element.GetRawText().Length;

        if (length > EvalResultLimit)
        {
            throw new ToolException(string.Create(CultureInfo.InvariantCulture, $"The result is {length} characters, over the limit of {EvalResultLimit}. Return an anonymous object with the fields you need."));
        }

        return element;
    }

    /// <summary>The exception with its stack trace cut below the script, where the frames of this tool begin.</summary>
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

    /// <summary>Compiles a script against every loaded assembly and loads it into <paramref name="context"/>.</summary>
    private static unsafe MethodInfo Compile(AssemblyLoadContext context, string code, string fileName, GLBaseControl? viewer, IViewer? fileViewer, CancellationToken cancellationToken)
    {
        var references = new List<MetadataReference>();
        var names = new List<string>();

        foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            var name = assembly.GetName().Name!;

            // Scripts of earlier calls that have not unloaded yet are named "eval-"
            if (assembly.IsDynamic || name.StartsWith("eval-", StringComparison.Ordinal) || !assembly.TryGetRawMetadata(out var pointer, out var length))
            {
                continue;
            }

            references.Add(AssemblyMetadata.Create(ModuleMetadata.CreateFromMetadata((nint)pointer, length)).GetReference());
            names.Add(name);
        }

        var source = CreateScriptSource(code, fileName, viewer, fileViewer, names);
        var tree = CSharpSyntaxTree.ParseText(source, encoding: Encoding.UTF8, cancellationToken: cancellationToken);

        var options = new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, optimizationLevel: OptimizationLevel.Debug, allowUnsafe: true)
            .WithMetadataImportOptions(MetadataImportOptions.All);
        TopLevelBinderFlags.SetValue(options, Enum.ToObject(TopLevelBinderFlags.PropertyType, IgnoreAccessibility));

        var compilation = CSharpCompilation.Create($"eval-{Guid.NewGuid():N}", [tree], references, options);

        using var assemblyStream = new MemoryStream();
        using var symbolStream = new MemoryStream();
        var result = compilation.Emit(assemblyStream, symbolStream, options: new EmitOptions(debugInformationFormat: DebugInformationFormat.PortablePdb), cancellationToken: cancellationToken);

        if (!result.Success)
        {
            var errors = result.Diagnostics.Where(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error).ToList();

            // Only the first few, because one mistake often fails every line after it
            var shown = string.Join('\n', errors.Take(EvalErrorLimit));

            throw new ToolException(string.Create(CultureInfo.InvariantCulture, $"The script does not compile, with {errors.Count} errors:\n{shown}"));
        }

        assemblyStream.Position = 0;
        symbolStream.Position = 0;

        return context.LoadFromStream(assemblyStream, symbolStream).GetType("EvalScript")!.GetMethod("Run", BindingFlags.Static | BindingFlags.NonPublic)!;
    }

    /// <summary>The C# name of the runtime type of a script parameter, so that a script needs no cast.</summary>
    private static string ScriptTypeName(object? value, Type declared) => (value?.GetType() ?? declared).FullName!.Replace('+', '.');

    /// <summary>
    /// The script as a static method. Its leading using directives go above the class, and the type
    /// declarations after its statements go below it.
    /// </summary>
    private static string CreateScriptSource(string code, string fileName, GLBaseControl? viewer, IViewer? fileViewer, List<string> assemblyNames)
    {
        var root = CSharpSyntaxTree.ParseText(code).GetCompilationUnitRoot();
        var usingsEnd = root.Usings.FullSpan.End;
        var firstType = root.Members.FirstOrDefault(static member => member is not GlobalStatementSyntax);
        var typesStart = firstType?.FullSpan.Start ?? code.Length;

        var usings = code[..usingsEnd];
        var body = code[usingsEnd..typesStart];
        var types = code[typesStart..];
        var bodyLine = usings.AsSpan().Count('\n') + 1;
        var typesLine = code.AsSpan(0, typesStart).Count('\n') + 1;

        var viewerType = ScriptTypeName(viewer, typeof(GLBaseControl));
        var fileViewerType = ScriptTypeName(fileViewer, typeof(IViewer));
        var accessChecks = string.Join('\n', assemblyNames.Select(static name => $"[assembly: System.Runtime.CompilerServices.IgnoresAccessChecksTo(\"{name}\")]"));

        // Each # is interpolated, because a line that starts with # is read as a directive when DEBUG is off
        return string.Create(CultureInfo.InvariantCulture, $$"""
            using System;
            using System.Collections.Generic;
            using System.IO;
            using System.Linq;
            using System.Numerics;
            using System.Text;
            using System.Windows.Forms;
            using GUI.Types.GLViewers;
            using OpenTK.Graphics.OpenGL;
            using ValveResourceFormat;
            using ValveResourceFormat.Renderer;
            using ValveResourceFormat.Renderer.SceneNodes;
            {{"#line"}} 1 "{{fileName}}"
            {{usings}}
            {{"#line default"}}
            {{accessChecks}}

            namespace System.Runtime.CompilerServices
            {
                [AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true)]
                internal sealed class IgnoresAccessChecksToAttribute(string assemblyName) : Attribute
                {
                    public string AssemblyName { get; } = assemblyName;
                }
            }

            internal static class EvalScript
            {
                private static object Run(GUI.MainForm MainForm, TabPage Tab, {{viewerType}} Viewer, {{fileViewerType}} FileViewer, GUI.Utils.VrfGuiContext GuiContext, global::ValveResourceFormat.Renderer.Renderer Renderer, global::ValveResourceFormat.Renderer.Scene Scene, Func<int, TabPage> TabById, Dictionary<string, object> State)
                {
            {{"#line"}} {{bodyLine}} "{{fileName}}"
            {{body}}
            {{"#line default"}}
                    return null;
                }
            }
            {{"#line"}} {{typesLine}} "{{fileName}}"
            {{types}}
            """);
    }
}
#endif
