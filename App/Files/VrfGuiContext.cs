using System.Diagnostics.CodeAnalysis;
using System.Threading.Tasks;
using ValvePak;
using ValveResourceFormat.IO;
using ValveResourceFormat.UI.Base;

namespace ValveResourceFormat.App.Files;

/// <summary>
/// Loader for an opened file or package, which keeps all packages around that file open.
/// A package closes with the last context that reads from it. Created and disposed on the UI thread.
/// </summary>
internal sealed class VrfGuiContext : GameFileLoader
{
    private static readonly GuiLoggerAdapter FileLoaderLogger = new(nameof(GameFileLoader));

    private readonly TaskCompletionSource DisposalCompletion = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Number of contexts opened from this one that have not closed yet.</summary>
    private int Children;

    private bool WantsToBeDisposed;
    private bool Disposed;

    /// <summary>Path on disk, or the path of an entry in the package of <see cref="ParentGuiContext"/>.</summary>
    public string FileName { get; }

    /// <summary>Context of the package or file that this file was opened from.</summary>
    public VrfGuiContext? ParentGuiContext { get; }

    /// <summary>Package of this context, or of the closest parent that has one.</summary>
    public new Package? CurrentPackage
    {
        get => base.CurrentPackage ?? ParentGuiContext?.CurrentPackage;
        set => base.CurrentPackage = value;
    }

    /// <summary>Jobs that several files of the package can share. The package closes only after all jobs ended.</summary>
    public JobOwner Jobs { get; } = new();

    /// <summary>
    /// Task that ends when the package of this context is closed.
    /// Closing waits for all child contexts, and then for <see cref="Jobs"/>.
    /// </summary>
    public Task DisposalCompleted => DisposalCompletion.Task;

    /// <summary>Creates the context without reading files. <see cref="GameFileLoader.MountGame"/> finds the game later, while the file loads.</summary>
    /// <param name="fileName">Path on disk, or the path of an entry in the package of the parent.</param>
    /// <param name="parentGuiContext">Context that the file is opened from, which must not have closed yet.</param>
    public VrfGuiContext(string fileName, VrfGuiContext? parentGuiContext) : base(null, fileName, FileLoaderLogger, mountGame: false)
    {
        FileName = fileName;
        ParentGuiContext = parentGuiContext;

        ParentGuiContext?.AddChild();
    }

    private void AddChild()
    {
        ObjectDisposedException.ThrowIf(Disposed, this);

        Children++;
    }

    private void RemoveChild()
    {
        Children--;

        if (Children == 0 && WantsToBeDisposed)
        {
            Dispose();
        }
    }

    [SuppressMessage("Usage", "CA2215:Dispose methods should call base class dispose", Justification = "Deferred to CloseAsync, which waits for the jobs first")]
    protected override void Dispose(bool disposing)
    {
        if (Disposed)
        {
            return;
        }

        if (Children > 0)
        {
            WantsToBeDisposed = true;
            return;
        }

        Disposed = true;

        // A closed owner starts no jobs, so closing the files needs another one
        var jobsEnded = Jobs.CloseAsync();
        new JobOwner().Start($"Close {FileName}", job => CloseAsync(job, jobsEnded));
    }

    private async Task CloseAsync(Job job, Task jobsEnded)
    {
        try
        {
            await job.Wait(jobsEnded);
            await job.Run(CloseFiles);
        }
        finally
        {
            ParentGuiContext?.RemoveChild();
            DisposalCompletion.SetResult();
        }
    }

    private void CloseFiles()
    {
        try
        {
            base.CurrentPackage?.Dispose();
        }
        finally
        {
            // Closes the packages of the game
            base.Dispose(disposing: true);
        }
    }
}
