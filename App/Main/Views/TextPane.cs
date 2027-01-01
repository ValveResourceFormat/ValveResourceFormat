using System.Threading;
using System.Threading.Tasks;
using ValveResourceFormat.App.Configuration;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Text;

namespace ValveResourceFormat.App.Main;

/// <summary>Text beside a list, which the view changes with the selected row. An error shows in its place. UI thread only.</summary>
/// <param name="tab">Tab that contains the view.</param>
/// <param name="source">Name of the viewer, for errors in the console.</param>
internal sealed class TextPane(Tab tab, string source)
{
    /// <summary>Text with a single empty line, while no row has a text.</summary>
    private static readonly TextDocument Empty = new(new TextBlock(ReadOnlyMemory<char>.Empty));

    /// <summary>Page around the text or error. Keeps the focus beside the list when one replaces the other.</summary>
    private readonly Page ContentPage = new(jobs: tab.Jobs);

    /// <summary>Shown text, which an error hides.</summary>
    private TextDocument Document = Empty;

    /// <summary>Page of the shown error, or null.</summary>
    private Page? ErrorContent;

    /// <summary>Job of the last <see cref="Show"/>, or null.</summary>
    private Job? Loading;

    /// <summary>Shows another text once it is ready, and the last one until then. Cancels an earlier call.</summary>
    /// <param name="name">Name of the row, for an error.</param>
    /// <param name="create">Function that creates the text on a separate thread.</param>
    public void Show(string name, Func<CancellationToken, TextDocument> create)
        => tab.Jobs.Restart(ref Loading, "Show text", job => LoadAsync(job, name, create));

    /// <summary>Shows an empty text.</summary>
    public void Clear()
    {
        Loading?.Cancel();
        Loading = null;
        Document = Empty;
        ErrorContent = null;
    }

    /// <summary>Creates and shows a text as a part of a job, such as the load of the view. An error shows in the pane.</summary>
    /// <param name="job">Job that creates the text.</param>
    /// <param name="name">Name of the row, for an error.</param>
    /// <param name="create">Function that creates the text on a separate thread.</param>
    public async Task LoadAsync(Job job, string name, Func<CancellationToken, TextDocument> create)
    {
        try
        {
            Document = await job.RunLong(() => create(job.Token));
            ErrorContent = null;
        }
        catch (Exception e) when (!job.IsCancelled)
        {
            var path = tab.Context!.DisplayPath;
            var context = $"{name} in {path}";
            Log.Error(source, $"Failed to display \"{context}\": {e}");

            Document = Empty;
            ErrorContent = new Page(new ErrorPage(tab.App, tab.Jobs, e, path, context).Build, jobs: tab.Jobs);
            UpdateChecker.OnErrorShown();
        }
    }

    public void Build(Ui ui)
    {
        using (ui.Page(ContentPage))
        using (ui.Stack())
        {
            ui.NextIsMain();

            if (ErrorContent != null)
            {
                ui.BuildPage(ErrorContent);
            }
            else
            {
                ui.TextViewer("Text", Document, Settings.Config.TextViewerFontSize);
            }

            ui.LoadingBar(Loading);
        }
    }
}
