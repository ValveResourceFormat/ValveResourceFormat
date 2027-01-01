using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.Viewers;

/// <summary>Title of the window while a job of a view takes longer than a moment. UI thread only.</summary>
/// <param name="tab">Tab that owns the view.</param>
/// <param name="title">Text in place of the path of the file.</param>
internal sealed class BusyTitle(Tab tab, string title)
{
    private readonly TabLabel BusyLabel = new(title, title, AppIcons.ForExtension(""));

    private BuildDelay Delay;
    private bool IsShown;

    /// <inheritdoc cref="View.TitleLabel"/>
    public TabLabel? Label => IsShown ? BusyLabel : null;

    /// <summary>Updates <see cref="Label"/>. Call in each build of the view.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="job">Newest job, or null before the first one.</param>
    public void Update(Ui ui, Job? job)
    {
        var isRunning = job is { Ended.IsCompleted: false };

        if (!isRunning)
        {
            Delay = default;
        }

        // A minimized window doesn't wake at the end of the delay
        IsShown = isRunning && (Delay.HasPassed(ui) || tab.App.Windows[0].PlatformWindow.IsMinimized);
    }
}
