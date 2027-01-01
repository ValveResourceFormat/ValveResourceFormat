#if DEBUG
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Threading.Tasks;
using ValveResourceFormat.Renderer.Shaders;
using ValveResourceFormat.UI.Base;

namespace ValveResourceFormat.App.Drawing;

/// <summary>Watches the shader files for the whole app. <see cref="ChangedFiles"/> keeps every change, so a hidden or loading view misses none.</summary>
/// <param name="uiQueue">Queue of the UI thread.</param>
/// <param name="jobs">Owner of the job that waits until the files are written.</param>
[SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable", Justification = "Lives as long as the process")]
internal sealed class ShaderWatcher(ThreadQueue uiQueue, JobOwner jobs)
{
    /// <summary>Name in the log for everything about reloading shaders.</summary>
    public const string LogName = "ShaderHotReload";

    /// <summary>Time without another change until the files count as written. An editor changes a file several times for each save.</summary>
    private static readonly TimeSpan SettleTime = TimeSpan.FromMilliseconds(100);

    /// <summary>Watcher of the source files, or null before <see cref="Start"/>.</summary>
    private FileSystemWatcher? Watcher;

    /// <summary>Changed files that are not in <see cref="ChangedFiles"/> yet. UI thread only.</summary>
    private readonly HashSet<string> UnsettledFiles = [];

    private Job? Settling;

    /// <summary>All files changed since the start, relative to the shader directory with forward slashes. Only grows. UI thread only.</summary>
    public List<string> ChangedFiles { get; } = [];

    /// <summary>Starts to watch the source files of the renderer.</summary>
    public void Start()
    {
        if (ShaderParser.ShaderSourceDirectory == null)
        {
            return;
        }

        Watcher = new FileSystemWatcher(ShaderParser.ShaderSourceDirectory, $"*{ShaderLoader.SlangExtension}")
        {
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite,
            IncludeSubdirectories = true,
            InternalBufferSize = 65536, // Largest size, for a change of the branch
        };

        Watcher.Changed += OnChanged;
        Watcher.Created += OnChanged;
        Watcher.Renamed += OnChanged;
        Watcher.EnableRaisingEvents = true;
    }

    private void OnChanged(object sender, FileSystemEventArgs e)
    {
        // A rename to a backup or temporary file is reported too
        if (e.Name?.EndsWith(ShaderLoader.SlangExtension, StringComparison.Ordinal) != true)
        {
            return;
        }

        Log.Debug(LogName, $"{e.ChangeType} {e.FullPath}");
        var file = e.Name.Replace(Path.DirectorySeparatorChar, '/');

        uiQueue.Post(() =>
        {
            UnsettledFiles.Add(file);
            jobs.Restart(ref Settling, "Read changed shaders", PublishAsync);
        });
    }

    private async Task PublishAsync(Job job)
    {
        await job.Delay(SettleTime);
        HashSet<string> files = [.. UnsettledFiles];

        try
        {
            // Before the views know, so that a file opened meanwhile already has the new text
            await job.Run(() => ShaderLoader.InvalidateParsedShaders(files));
        }
        catch (IOException e)
        {
            // A change of the branch can delete a folder that is just being listed
            Log.Error(LogName, e.Message);
        }

        ChangedFiles.AddRange(files);
        UnsettledFiles.Clear();
    }
}
#endif
