using System.Linq;
using System.Threading.Tasks;
using ValvePak;
using ValveResourceFormat.App.Configuration;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.PackageBrowser;

/// <summary>File of a package that shows in place of the list, until the next one is ready. UI thread only.</summary>
/// <param name="tab">Tab of the package.</param>
internal sealed class QuickPreview(Tab tab)
{
    /// <summary>Time for the second click of a double click, which opens a tab instead.</summary>
    private static readonly TimeSpan LoadDelay = TimeSpan.FromMilliseconds(200);

    /// <summary>Preview that loads behind the content, or waits for <see cref="LoadDelay"/>. Null for none.</summary>
    private Tab? Next;

    /// <summary>Ends with the first picture of <see cref="Next"/>. Null before the first wait for one.</summary>
    private TaskCompletionSource? NextReady;

    /// <summary>Job of <see cref="Tab.Loads"/> that loads <see cref="Next"/>, or waits for the list. Null before the first one.</summary>
    private Job? Loading;

    /// <summary>Preview that shows, or null for the list.</summary>
    public Tab? Shown { get; private set; }

    /// <summary>Label of the file that loads, else of the one that shows, or null for the package.</summary>
    public TabLabel? TitleLabel => (Next ?? Shown)?.TitleLabel;

    /// <summary>Preview that shows and the one that loads.</summary>
    public IEnumerable<Tab> Tabs
    {
        get
        {
            if (Shown != null)
            {
                yield return Shown;
            }

            if (Next != null)
            {
                yield return Next;
            }
        }
    }

    /// <summary>Whether the selected tab is the one of the package.</summary>
    private bool IsTabShown => tab.App.Pane.FindList(tab)?.Selected == tab;

    /// <summary>Whether the settings and the type of a file allow a preview.</summary>
    public static bool CanPreview(PackageEntry file)
        => Settings.PreviewsFiles.Value && file.TypeName is not ("vpk" or "vmap_c");

    /// <summary>Loads a file in place of the one that loads now. The content stays until the file is ready.</summary>
    public void Load(PackageEntry file)
    {
        if (Next?.Context!.Entry == file)
        {
            return;
        }

        // The user can come back to the shown file before another one is ready
        if (Shown?.Context!.Entry == file)
        {
            CancelLoad();
            return;
        }

        CloseNext();
        var next = tab.App.CreatePreview(new VrfGuiContext(file, tab.Context!), tab);
        Next = next;
        tab.Loads.Restart(ref Loading, "Preview file", job => LoadAsync(next, job));
    }

    private async Task LoadAsync(Tab next, Job job)
    {
        await job.Delay(LoadDelay);
        await job.Wait(next.Load());

        // A viewer draws no picture in a hidden tab
        if (!next.IsReady && IsTabShown)
        {
            NextReady = new(TaskCreationOptions.RunContinuationsAsynchronously);
            await job.Wait(NextReady.Task);
        }

        await WaitForAnswersAsync(job);
        CloseShown();
        Shown = next;
        Next = null;
        next.ShownView?.Start();
    }

    /// <summary>Waits until no job of <see cref="Shown"/> asks the user. A job ends after it has used the answer.</summary>
    private async Task WaitForAnswersAsync(Job job)
    {
        while (Shown?.AskingJob is { } asking)
        {
            await job.Wait(asking.Ended);
        }
    }

    /// <summary>Drops the file that loads unless that one is selected. A held key moves the selection before the tree reports the row.</summary>
    /// <param name="selected">File of the selected row, or null for a folder.</param>
    public void FollowSelection(PackageEntry? selected)
    {
        if (Next != null && Next.Context!.Entry != selected)
        {
            CancelLoad();
        }
    }

    /// <summary>Drops the file that loads. The content stays.</summary>
    public void CancelLoad()
    {
        Loading?.Cancel();
        Loading = null;
        CloseNext();
    }

    /// <summary>Shows the list again at once.</summary>
    public void Close()
    {
        CancelLoad();
        CloseShown();
    }

    /// <summary>Shows the list once the new rows are there. Call <see cref="CancelLoad"/> before.</summary>
    /// <param name="sorted">Task that ends with the new rows.</param>
    public void CloseAfter(Task sorted)
    {
        if (Shown == null)
        {
            return;
        }

        tab.Loads.Restart(ref Loading, "Show list", async job =>
        {
            await job.Wait(sorted);
            await WaitForAnswersAsync(job);
            CloseShown();
        });
    }

    /// <summary>Closes the previews of removed files, and takes over the new names of the others.</summary>
    /// <param name="removed">Files that the package doesn't have any more.</param>
    public void FollowChange(HashSet<PackageEntry> removed)
    {
        if (Next != null && removed.Contains(Next.Context!.Entry!))
        {
            CancelLoad();
        }

        if (Shown != null && removed.Contains(Shown.Context!.Entry!))
        {
            CloseShown();
        }

        foreach (var preview in Tabs)
        {
            preview.UpdateFileName();
        }
    }

    private void CloseNext()
    {
        if (Next != null)
        {
            tab.App.Closing.CloseAfterFrame(Next);
            Next = null;
        }
    }

    private void CloseShown()
    {
        if (Shown != null)
        {
            tab.App.Closing.CloseAfterFrame(Shown);
            Shown = null;
        }
    }

    /// <summary>Builds the file that loads out of sight, so that a viewer gets a size and draws. Call in a <see cref="Ui.Stack"/>.</summary>
    public void BuildNext(Ui ui)
    {
        // The build of the page would begin the load before the end of the delay
        if (Next is null or { IsLoading: true })
        {
            return;
        }

        using (ui.Behind())
        {
            ui.BuildPage(Next.Page);
        }

        if (Next.IsReady)
        {
            NextReady?.TrySetResult();
        }
    }

    /// <summary>Builds the moving bar over the content while another file loads.</summary>
    public void BuildLoadingBar(Ui ui) => ui.LoadingBar(Loading);

    /// <summary>Closes both files together with the tab of the package, after all jobs.</summary>
    public Task CloseAsync() => Task.WhenAll(Tabs.Select(static preview => preview.CloseAsync()));
}
