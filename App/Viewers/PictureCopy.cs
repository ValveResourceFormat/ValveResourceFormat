using System.Threading.Tasks;
using ValveResourceFormat.App.Drawing;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.Viewers;

/// <summary>Copies the picture of a viewer to the clipboard. UI thread only.</summary>
/// <param name="tab">Tab that owns the view.</param>
/// <param name="viewer">Viewer that draws the picture.</param>
internal sealed class PictureCopy(Tab tab, GLBaseControl viewer)
{
    private readonly BusyTitle Title = new(tab, "Copying image to clipboard…");

    /// <summary>Newest copy, or null before the first one.</summary>
    private Job? LastCopy;

    /// <inheritdoc cref="View.TitleLabel"/>
    public TabLabel? BusyLabel => Title.Label;

    /// <summary>Updates <see cref="BusyLabel"/>. Call in each build of the view.</summary>
    public void Update(Ui ui) => Title.Update(ui, LastCopy);

    /// <summary>Copies the picture in the background, in place of a copy that still runs.</summary>
    public void Start() => tab.Jobs.Restart(ref LastCopy, "Copy image", CopyAsync);

    private async Task CopyAsync(Job job)
    {
        try
        {
            await job.Run(() => tab.App.Platform.SetClipboardPicture(viewer.ReadPictureAsync));
        }
        catch (OperationCanceledException) when (viewer.Error != null)
        {
            // The tab shows the error of the viewer
        }
    }
}
