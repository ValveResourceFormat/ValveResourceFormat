#if DEBUG
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Diagnostics.CodeAnalysis;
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
using ValveResourceFormat.App.Main;

namespace ValveResourceFormat.App.Mcp;

/// <summary>The tool that runs C# scripts inside of the viewer.</summary>
internal sealed class EvalTool(Application app)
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

    [Tool("Compile and run C# statements in the viewer process, with access to private members. The script is a method body, with type declarations allowed after the statements: `return` a value to get it back as JSON with snake_case names, and `await` does not work. Parameters of the script: App, and State, a Dictionary<string, object> that lasts between calls. Runs on the UI thread. Prefer the other tools for what they cover.")]
    private async Task<object> Eval(
        [Description("C# statements, optionally led by using directives.")] string? code = null,
        [Description("Absolute path of a file with the statements, instead of 'code'.")] string? path = null,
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

        // Scripts see only loaded assemblies, and the start of the UI thread loads the ones they import
        await app.OnUi(static () => true, cancellationToken).ConfigureAwait(false);

        var context = new AssemblyLoadContext("eval", isCollectible: true);

        try
        {
            var method = ScriptCompiler.Compile(context, code!, fileName, cancellationToken);
            var wait = TimeSpan.FromSeconds(timeout) + EvalAbortGrace;

            return await app.OnUi(() => ExecuteScript(method, timeout, cancellationToken), cancellationToken, wait).ConfigureAwait(false);
        }
        finally
        {
            context.Unload();
        }
    }

    /// <summary>Runs a script and serializes the result on the calling thread, so the timeout covers both.</summary>
    private JsonElement ExecuteScript(MethodInfo method, int timeout, CancellationToken cancellationToken)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(TimeSpan.FromSeconds(timeout));

        var result = default(JsonElement);

        try
        {
#pragma warning disable SYSLIB0046 // ControlledExecution is the only way to stop a script that never returns
            ControlledExecution.Run(() => result = InvokeScript(method, limit.Token), limit.Token);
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

    private JsonElement InvokeScript(MethodInfo method, CancellationToken abort)
    {
        object? returned;

#pragma warning disable CA1031 // A script can throw anything
        try
        {
            returned = method.Invoke(null, BindingFlags.DoNotWrapExceptions, null, [app, EvalState], null);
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

    [return: NotNullIfNotNull(nameof(e))]
    private static string? DescribeException(Exception? e)
    {
        if (e == null)
        {
            return null;
        }

        var description = $"{e.GetType().Name}: {e.Message}";

        if (e.InnerException == null)
        {
            return description;
        }

        return $"{description} ---> {DescribeException(e.InnerException)}";
    }
}
#endif
