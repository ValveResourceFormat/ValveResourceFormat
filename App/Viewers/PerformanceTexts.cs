using ValveResourceFormat.App.Drawing;
using ValveResourceFormat.Renderer;

namespace ValveResourceFormat.App.Viewers;

/// <summary>
/// Pages with performance numbers over the picture of a 3D view. The Tab key goes through <see cref="Pages"/>.
/// The renderer collects numbers only for the shown page and for <see cref="CapturesForTool"/>.
/// </summary>
internal sealed class PerformanceTexts
{
    private enum PerformancePage
    {
        Off,
        Stats,
        Timings,
        Allocations,
    }

    /// <summary>Names of all pages, of which the first one shows nothing.</summary>
    public static readonly IReadOnlyList<string> Pages = Enum.GetNames<PerformancePage>();

    private readonly Renderer.Renderer Renderer;

    /// <summary>Page on the viewer thread, published as <see cref="Page"/>.</summary>
    private PerformancePage ShownPage;

    /// <summary>Index of the shown page in <see cref="Pages"/>.</summary>
    public ViewerValue<int> Page { get; }

    /// <summary>Whether a tool needs the counters and timings, whatever page shows. Viewer thread only.</summary>
    public bool CapturesForTool
    {
        get;
        set
        {
            field = value;
            UpdateCapture();
        }
    }

    /// <param name="values">Values of the viewer.</param>
    /// <param name="input">Input of the view with the Tab key.</param>
    /// <param name="renderer">Renderer that collects the numbers.</param>
    public PerformanceTexts(ViewerValues values, ViewerInput input, Renderer.Renderer renderer)
    {
        Renderer = renderer;
        Page = values.Add(() => (int)ShownPage, Show);
        input.TabPressed += ShowNext;
    }

    private void ShowNext() => Page.Set((Page.Value + 1) % Pages.Count);

    private void Show(int page)
    {
        ShownPage = (PerformancePage)page;
        UpdateCapture();
    }

    private void UpdateCapture()
    {
        var stats = Renderer.PerfStats;
        stats.Capture = CapturesForTool || ShownPage == PerformancePage.Stats;
        stats.Timings.Capture = CapturesForTool || ShownPage == PerformancePage.Timings;
        stats.Allocations.Capture = ShownPage == PerformancePage.Allocations;
    }

    /// <summary>Adds the texts of the page. Viewer thread only.</summary>
    /// <param name="textRenderer">Renderer that draws the texts.</param>
    /// <param name="top">Baseline of the first line as a part of the height of the picture.</param>
    public void Draw(TextRenderer textRenderer, float top)
    {
        var stats = Renderer.PerfStats;

        switch (ShownPage)
        {
            case PerformancePage.Stats:
                stats.DisplayStats(textRenderer, Renderer.Camera, Renderer.Scenes, Renderer.MainViewState?.LightBinner, y: top);
                break;

            case PerformancePage.Timings:
                stats.Timings.DisplayTimings(textRenderer, Renderer.Camera, y: top);
                break;

            case PerformancePage.Allocations:
                stats.Allocations.DisplayAllocations(textRenderer, Renderer.Camera, y: top);
                break;
        }
    }
}
