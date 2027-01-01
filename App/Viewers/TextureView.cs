using System.Threading.Tasks;
using SkiaSharp;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.Viewers;

/// <summary>View with the picture of a <see cref="GLTextureViewer"/>.</summary>
/// <param name="tab">Tab that owns the view.</param>
/// <param name="viewer">Viewer that draws the picture, not started yet.</param>
internal sealed class TextureView(Tab tab, GLTextureViewer viewer) : ViewerView<GLTextureViewer>(tab, viewer)
{
    private static readonly KeyHint[] Hints =
    [
        new("←→↑↓", "Pan", AppIcons.Icons["Keys.ArrowsHorizontal"], AppIcons.Icons["Keys.ArrowsVertical"]),
        new("Scroll", "Zoom", AppIcons.Icons["Keys.MouseScroll"]),
        new("Ctrl+Scroll", "Pan H", AppIcons.Icons["Keys.Ctrl"], AppIcons.Icons["Keys.MouseScroll"]),
        new("Shift+Scroll", "Pan V", AppIcons.Icons["Keys.Shift"], AppIcons.Icons["Keys.MouseScroll"]),
        new("Ctrl+0", "Reset zoom", AppIcons.Icons["Keys.Ctrl"], AppIcons.Icons["Keys.0"]),
        new("Ctrl+±", "Zoom", AppIcons.Icons["Keys.Ctrl"], AppIcons.Icons["Keys.Plus"], AppIcons.Icons["Keys.Minus"]),
        new("Ctrl+C", "Copy", AppIcons.Icons["Keys.Ctrl"], AppIcons.Icons["Keys.C"]),
        new("F11", "Fullscreen", AppIcons.Icons["Keys.F11"]),
    ];

    /// <summary>Zoom of the last drawing of a vector image that was started, or null while the picture is sharp. An error is not tried again until the zoom changes.</summary>
    private float? TriedZoom;

    /// <summary>Last job that draws a vector image, or null.</summary>
    private Job? Drawing;

    /// <summary>Last drawing of a vector image, which the viewer disposes after the upload. Null before the first one.</summary>
    private SKBitmap? LastDrawing;

    public override KeyHint[] KeyHints => Hints;

    /// <summary>False for an image file, whose sidebar is at the left in each view.</summary>
    protected override bool HasSidebarAtRight => Viewer.IsResource && base.HasSidebarAtRight;

    public override void Build(Ui ui)
    {
        var outdatedZoom = Viewer.OutdatedZoom.Value;

        if (outdatedZoom == null)
        {
            TriedZoom = null;
        }
        else if (outdatedZoom != TriedZoom && Drawing is not { Ended.IsCompleted: false })
        {
            // One at a time, and only for the newest zoom
            TriedZoom = outdatedZoom;
            Drawing = Tab.Jobs.Start("Draw vector image", DrawVectorImageAsync);
        }

        base.Build(ui);
    }

    /// <summary>Draws a vector image in the size of <see cref="TriedZoom"/>. The old picture stays until then, and after an error.</summary>
    private async Task DrawVectorImageAsync(Job job)
    {
        var image = Viewer.Svg!;
        var zoom = TriedZoom!.Value;

        try
        {
            LastDrawing = await job.RunLong(() => image.Draw(image.Size * zoom));
            await job.Wait(Viewer.ShowDrawing(LastDrawing, zoom));
        }
        catch (OperationCanceledException) when (Viewer.Error != null)
        {
            // The tab shows the error of the viewer
        }
        catch (Exception e) when (!job.IsCancelled)
        {
            Log.Error(nameof(TextureView), $"Failed to draw the vector image: {e}");
        }
    }

    protected override void BuildSidebar(Ui ui)
    {
        if (ui.Button("Reset zoom"))
        {
            Viewer.ViewportInput.ResetZoom();
        }

        if (Viewer.TextureData is { } texture)
        {
            using (ui.Group("Texture"))
            {
                ui.Label($"Size: {texture.Width}x{texture.Height}");
                ui.Label($"Format: {texture.Format}");
            }

            using (ui.Group("View"))
            {
                BuildChannels(ui);
            }
        }
        else if (Viewer.HasChannels)
        {
            BuildChannels(ui);
        }
    }

    private void BuildChannels(Ui ui)
    {
        using (ui.Column("Channels:"))
        {
            ui.Dropdown("", Viewer.Channels, ChannelChoice.Names);
        }

        using (ui.Column("Sampling:"))
        {
            ui.Dropdown("", Viewer.Sampling, GLTextureViewer.SamplingNames);
        }
    }

    protected override void BuildStatus(Ui ui) => ui.Label($"Zoom: {Viewer.Zoom.Value * 100:0.0}% (scroll to change)", wraps: true);

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();

        // The viewer has ended, and so have the jobs of the tab
        LastDrawing?.Dispose();
        Viewer.Svg?.Dispose();
    }
}
