#if DEBUG
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Metadata;
using System.Runtime.Loader;
using System.Text;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Emit;
using ValveResourceFormat.App.Drawing;
using ValveResourceFormat.App.Main;

namespace ValveResourceFormat.App.Mcp;

/// <summary>Compiles the C# statements of a script into a method.</summary>
internal static class ScriptCompiler
{
    private const int EvalErrorLimit = 5;

    /// <summary>The binder flag that makes the compiler skip all accessibility checks.</summary>
    private const uint IgnoreAccessibility = 1u << 22;

    private static readonly PropertyInfo TopLevelBinderFlags = typeof(CSharpCompilationOptions).GetProperty("TopLevelBinderFlags", BindingFlags.Instance | BindingFlags.NonPublic)!;

    /// <summary>Compiles a script against every loaded assembly and loads it into <paramref name="context"/>.</summary>
    /// <param name="context">Context that the caller unloads after the script.</param>
    /// <param name="code">Statements of the script.</param>
    /// <param name="fileName">File name for error messages.</param>
    /// <param name="viewer">Argument for <c>Viewer</c>, whose type the script sees.</param>
    /// <param name="fileViewer">Argument for <c>FileViewer</c>, whose type the script sees.</param>
    /// <param name="cancellationToken">Token of the tool.</param>
    public static unsafe MethodInfo Compile(AssemblyLoadContext context, string code, string fileName, GLBaseControl? viewer, IViewer? fileViewer, CancellationToken cancellationToken)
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

            // Show only the first few errors, because one mistake often fails every line after it
            var shown = string.Join('\n', errors.Take(EvalErrorLimit));

            throw new ToolException(string.Create(CultureInfo.InvariantCulture, $"The script does not compile, with {errors.Count} errors:\n{shown}"));
        }

        assemblyStream.Position = 0;
        symbolStream.Position = 0;

        return context.LoadFromStream(assemblyStream, symbolStream).GetType("EvalScript")!.GetMethod("Run", BindingFlags.Static | BindingFlags.NonPublic)!;
    }

    /// <summary>Gets the C# name of the runtime type of a script parameter, so that a script needs no cast.</summary>
    private static string GetScriptTypeName(object? value, Type declared) => (value?.GetType() ?? declared).FullName!.Replace('+', '.');

    /// <summary>Wraps the script in a static method. Using directives go above the class, and type declarations below.</summary>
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

        var viewerType = GetScriptTypeName(viewer, typeof(GLBaseControl));
        var fileViewerType = GetScriptTypeName(fileViewer, typeof(IViewer));
        var accessChecks = string.Join('\n', assemblyNames.Select(static name => $"[assembly: System.Runtime.CompilerServices.IgnoresAccessChecksTo(\"{name}\")]"));

        // Each # is interpolated, because a line that starts with # is read as a directive when DEBUG is off
        return string.Create(CultureInfo.InvariantCulture, $$"""
            using System;
            using System.Collections.Generic;
            using System.IO;
            using System.Linq;
            using System.Numerics;
            using System.Text;
            using OpenTK.Graphics.OpenGL;
            using ValveResourceFormat;
            using ValveResourceFormat.App.Drawing;
            using ValveResourceFormat.App.Main;
            using ValveResourceFormat.App.Mcp;
            using ValveResourceFormat.App.Viewers;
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
                private static object Run(Application App, Tab Tab, global::{{viewerType}} Viewer, global::{{fileViewerType}} FileViewer, global::ValveResourceFormat.App.Files.VrfGuiContext GuiContext, global::ValveResourceFormat.Renderer.Renderer Renderer, global::ValveResourceFormat.Renderer.Scene Scene, Func<int, Tab> TabById, Dictionary<string, object> State)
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
