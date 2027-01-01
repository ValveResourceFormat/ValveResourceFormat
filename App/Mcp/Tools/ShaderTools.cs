#if DEBUG
using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ValveResourceFormat.App.Drawing;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.Renderer.Shaders;

namespace ValveResourceFormat.App.Mcp;

/// <summary>Tools for the shaders of the renderer.</summary>
internal sealed class ShaderTools(Application app, ViewerFinder viewerFinder)
{
    /// <summary>Longest wait for the viewers of all tabs together.</summary>
    private static readonly TimeSpan ReloadTimeout = TimeSpan.FromMinutes(5);

    [Tool("Recompile the shaders of every open tab from the source tree. Saving a shader file already reloads the shown tab. A compile or link error is returned, and the shaders that failed keep their previous programs.")]
    private async Task<object> ReloadShaders(
        [Description("Only the shaders built from this file, such as csgo_complex.frag.slang. An include reloads every shader that includes it.")] string? name = null,
        CancellationToken cancellationToken = default)
    {
        var changedFiles = name == null ? null : FindFiles(name);
        var viewers = await app.OnUi(FindViewers, cancellationToken).ConfigureAwait(false);

        var errors = await UiCalls.LimitWait(
            token => Task.WhenAll(viewers.Select(found => Reload(found.Title, found.Viewer, changedFiles, token))),
            cancellationToken,
            ReloadTimeout).ConfigureAwait(false);
        var failures = errors.OfType<string>().ToArray();

        if (failures.Length > 0)
        {
            throw new ToolException(string.Join("\n\n", failures));
        }

        await RedrawActiveTab(cancellationToken).ConfigureAwait(false);
        return new { Reloaded = name ?? "all" };
    }

    /// <summary>Finds the source files with a name in all folders, as paths relative to the shader directory with forward slashes.</summary>
    private static HashSet<string> FindFiles(string name)
    {
        var sources = ShaderParser.ShaderSourceDirectory!;
        var files = Directory.EnumerateFiles(sources, Path.GetFileName(name), SearchOption.AllDirectories)
            .Select(path => Path.GetRelativePath(sources, path).Replace(Path.DirectorySeparatorChar, '/'))
            .ToHashSet();

        if (files.Count == 0)
        {
            throw new ArgumentException($"No shader source file '{name}' in {sources}.");
        }

        return files;
    }

    /// <summary>Lists the first viewer of each loaded tab, with the title of the tab. Call on the UI thread.</summary>
    private List<(string Title, GLBaseControl Viewer)> FindViewers()
    {
        List<(string Title, GLBaseControl Viewer)> viewers = [];

        foreach (var tab in app.Pane.AllTabs)
        {
            if (TabFinder.GetViewer(tab) is { } viewer)
            {
                viewers.Add((tab.Title, viewer));
            }
        }

        return viewers;
    }

    /// <returns>Title of the tab with the errors, or null when the shaders were reloaded or the tab was closed.</returns>
    private static async Task<string?> Reload(string title, GLBaseControl viewer, HashSet<string>? changedFiles, CancellationToken cancellationToken)
    {
        try
        {
            await viewer.ReloadShaders(changedFiles).WaitAsync(cancellationToken).ConfigureAwait(false);
            return null;
        }
        catch (ShaderLoader.ShaderCompilerException e)
        {
            return $"{title}: {e.Message}";
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return null;
        }
    }

    /// <summary>Waits for a frame with the new shaders, unless the active tab shows no viewer.</summary>
    private async Task RedrawActiveTab(CancellationToken cancellationToken)
    {
        var (tab, viewer, size) = await app.OnUi(() =>
        {
            var tab = app.ActiveTab;
            var viewer = tab == null ? null : TabFinder.GetViewer(tab);
            var size = viewer == null ? Size.Empty : viewerFinder.GetShownSize(viewer);
            return (tab, viewer, size);
        }, cancellationToken).ConfigureAwait(false);

        if (tab != null && viewer != null)
        {
            await viewerFinder.Redraw(tab, viewer, size, cancellationToken).ConfigureAwait(false);
        }
    }
}
#endif
