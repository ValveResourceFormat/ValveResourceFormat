#if DEBUG
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using ValveResourceFormat.App.Drawing;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.Viewers;

/// <summary>Reloads the shaders of a viewer after a change of a file or a click, and shows the errors. UI thread only.</summary>
/// <param name="tab">Tab that owns the view.</param>
/// <param name="viewer">Viewer that compiles the shaders, not started yet.</param>
internal sealed class ShaderHotReload(Tab tab, GLBaseControl viewer)
{
    private const string ReloadingTitle = "Reloading shaders…";
    private const string FailedTitle = "Failed to reload shaders";

    private readonly BusyTitle Title = new(tab, ReloadingTitle);

    /// <summary>All changes since the start of the app.</summary>
    private readonly List<string> ChangedFiles = tab.App.ShaderWatcher.ChangedFiles;

    /// <summary>Number of <see cref="ChangedFiles"/> at the last reload.</summary>
    private int LoadedFileCount = tab.App.ShaderWatcher.ChangedFiles.Count;

    /// <summary>Newest reload, which ends last, or null before the first one.</summary>
    private Job? LastReload;

    /// <summary>Open dialog with the errors of the last reload after a change, or null.</summary>
    private MessageDialog? ErrorDialog;

    /// <inheritdoc cref="View.TitleLabel"/>
    public TabLabel? BusyLabel => Title.Label;

    /// <summary>Starts to reload the changed files, and updates <see cref="BusyLabel"/>. Call in each build of the view, so that a hidden view waits.</summary>
    public void Update(Ui ui)
    {
        if (LoadedFileCount < ChangedFiles.Count)
        {
            var files = ChangedFiles.Skip(LoadedFileCount).ToHashSet();
            LoadedFileCount = ChangedFiles.Count;
            LastReload = tab.Jobs.Start("Reload changed shaders", job => ReloadChangedAsync(job, files));
        }

        Title.Update(ui, LastReload);
    }

    public void BuildButton(Ui ui)
    {
        if (ui.Button("Reload shaders"))
        {
            LoadedFileCount = ChangedFiles.Count;
            LastReload = tab.Jobs.Start("Reload shaders", job => ReloadAsync(job, changedFiles: null));
        }
    }

    private async Task ReloadAsync(Job job, HashSet<string>? changedFiles)
    {
        try
        {
            await job.Wait(viewer.ReloadShaders(changedFiles));
        }
        catch (OperationCanceledException) when (viewer.Error != null)
        {
            // The tab shows the error of the viewer
        }
    }

    private async Task ReloadChangedAsync(Job job, HashSet<string> changedFiles)
    {
        var started = Stopwatch.GetTimestamp();
        ErrorDialog?.Title = ReloadingTitle;

        try
        {
            await ReloadAsync(job, changedFiles);
            ErrorDialog?.Cancel();
            ErrorDialog = null;
        }
        catch (Exception e) when (!job.IsCancelled)
        {
            Log.Error(ShaderWatcher.LogName, e.Message);
            ShowErrors(e.Message);
        }

        Log.Debug(ShaderWatcher.LogName, $"Shader reload time: {Stopwatch.GetElapsedTime(started)}");
    }

    /// <summary>Shows the errors in the open dialog, or opens one.</summary>
    private void ShowErrors(string errors)
    {
        if (ErrorDialog != null)
        {
            ErrorDialog.Title = FailedTitle;
            ErrorDialog.Text = errors;
            return;
        }

        var dialog = new MessageDialog(MessageIcon.Error, FailedTitle, errors);
        ErrorDialog = dialog;

        tab.Jobs.Start("Show shader errors", async job =>
        {
            try
            {
                await dialog.Ask(tab.App.Windows[0].Content, job);
            }
            finally
            {
                // A later reload may have opened another one
                if (ErrorDialog == dialog)
                {
                    ErrorDialog = null;
                }
            }
        });
    }
}
#endif
