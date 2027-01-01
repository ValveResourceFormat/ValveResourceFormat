using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ValvePak;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Platform;
using ValveResourceFormat.IO;
using ValveResourceFormat.UI.Base;

namespace ValveResourceFormat.App.Main;

/// <summary>Finds and opens files that are dragged onto a window, also those of the package in the selected tab. UI thread only.</summary>
internal sealed class DroppedFiles(Application app, AppWindow window)
{
    /// <summary>Last job of <see cref="CanOpenAsync"/>, or null.</summary>
    private Job? Search;

    private bool TakesDrops => window.Content.TakesInput && !app.Closing.IsClosing;

    /// <summary>Returns whether <see cref="Open"/> would open a file. The task of an older call may never end.</summary>
    public Task<bool> CanOpenAsync(DraggedPaths dragged)
    {
        if (!TakesDrops)
        {
            return Task.FromResult(false);
        }

        var answer = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        app.Jobs.Restart(ref Search, "Find dragged files", async job =>
        {
            using var package = CreatePackageContext(app.ActiveTab);
            answer.SetResult(await job.RunLong(() => Find(dragged, package, job.Token).Any()));
        });

        return answer.Task;
    }

    /// <summary>Opens each file in a tab, those on disk first, and brings the window to the front.</summary>
    public void Open(DraggedPaths dropped)
    {
        if (!TakesDrops)
        {
            return;
        }

        app.Jobs.Start("Open dropped files", async job =>
        {
            var tab = app.ActiveTab;

            // Keeps the package open when the tab closes meanwhile
            using var package = CreatePackageContext(tab);
            var files = await job.RunLong(() => Find(dropped, package, job.Token).ToList());

            if (files.Count == 0)
            {
                return;
            }

            app.OpenFiles([.. files.Select(static file => file.PathOnDisk).OfType<string>()]);

            foreach (var entry in files.Select(static file => file.Entry).OfType<PackageEntry>())
            {
                app.Open(new VrfGuiContext(entry, tab.Context!), openedFrom: tab);
            }

            app.Platform.RaiseWindow(window.PlatformWindow);
        });
    }

    /// <summary>Creates a child of the context of a tab that shows a package, or returns null for another tab.</summary>
    private static VrfGuiContext? CreatePackageContext(Tab tab) => tab.View is { ShowsPackage: true } ? tab.Context!.CreateChild() : null;

    /// <summary>Finds the files one by one, in the order of the paths. Folders and everything else are left out.</summary>
    /// <param name="dragged">Files or text.</param>
    /// <param name="package">Context of the package for the lines of a text, or null.</param>
    /// <param name="cancellationToken">Token that stops the search.</param>
    private static IEnumerable<(string? PathOnDisk, PackageEntry? Entry)> Find(DraggedPaths dragged, VrfGuiContext? package, CancellationToken cancellationToken)
    {
        foreach (var path in dragged.Paths)
        {
            cancellationToken.ThrowIfCancellationRequested();

            // Text can come from a web page, and must not reach network shares
            if (dragged.IsText && LinkedFile.IsNetworkOrDevicePath(path))
            {
                continue;
            }

            if (Path.IsPathRooted(path) && File.Exists(path))
            {
                yield return (path, null);
            }
            else if (dragged.IsText && FindInPackage(path, package) is { } entry)
            {
                yield return (null, entry);
            }
        }
    }

    private static PackageEntry? FindInPackage(string path, VrfGuiContext? context)
    {
        if (context?.CurrentPackage is not { } package)
        {
            return null;
        }

        return context.FindEntry(package, path) ?? context.FindEntry(package, path + GameFileLoader.CompiledFileSuffix);
    }
}
