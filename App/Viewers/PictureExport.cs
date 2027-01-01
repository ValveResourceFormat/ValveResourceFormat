using System.IO;
using System.Threading.Tasks;
using SkiaSharp;
using ValveResourceFormat.App.Drawing;
using ValveResourceFormat.App.Export;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.App.Platform;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.Viewers;

/// <summary>Saves the picture of a viewer as an image file. UI thread only.</summary>
/// <param name="tab">Tab that owns the view.</param>
/// <param name="viewer">Viewer that draws the picture.</param>
internal sealed class PictureExport(Tab tab, GLBaseControl viewer)
{
    private static readonly FileType Jpg = new("JPG Image", "jpg");
    private static readonly FileType[] Types = [new("PNG Image", "png"), Jpg];

    /// <summary>Builds the button, with the key for a copy beside it.</summary>
    public void Build(Ui ui)
    {
        using (ui.Row(hasSpacing: true))
        {
            if (ui.Button("Save to disk…"))
            {
                Start();
            }

            ui.Label("or Ctrl-C to copy", wraps: true);
        }
    }

    /// <summary>Asks for a name, and saves the picture as it is after the answer.</summary>
    public void Start() => tab.Jobs.Start("Save image", AskAsync);

    private async Task AskAsync(Job job)
    {
        var name = Path.GetFileNameWithoutExtension(tab.Context!.FileName);

        if (await AppFileDialogs.SaveFile(tab.App, job, "Save an Image File", $"{name}.png", Types) is { } file)
        {
            Save(file);
        }
    }

    /// <summary>Starts the task that writes the picture to a chosen file.</summary>
    internal void Save(FileToSave file)
    {
        var context = tab.Context!;
        var name = Path.GetFileName(context.FileName);

        var image = new FileToExport(name, context.DisplayPath, null, ExportFormat.AsIs, file.Path);

        ExportFile.StartTask(tab.App, context, image, job => CreateImageAsync(job, file.Type == Jpg));
    }

    private async Task<byte[]> CreateImageAsync(Job job, bool isJpg)
    {
        SKBitmap picture;

        try
        {
            picture = await job.Run(viewer.ReadPictureAsync);
        }
        catch (OperationCanceledException) when (!job.IsCancelled)
        {
            // The viewer has failed, or the tab was closed before the viewer drew the picture
            viewer.ThrowIfFailed();
            job.Cancel();
            throw;
        }

        using (picture)
        {
            return await job.RunLong(() => Encode(picture, isJpg));
        }
    }

    private static byte[] Encode(SKBitmap picture, bool isJpg)
    {
        using var pixels = picture.PeekPixels();
        using var image = isJpg
            ? pixels.Encode(new SKJpegEncoderOptions(100, SKJpegEncoderDownsample.Downsample420, SKJpegEncoderAlphaOption.BlendOnBlack))
            : pixels.Encode(SKEncodedImageFormat.Png, 100);

        return image?.ToArray() ?? throw new InvalidOperationException("Failed to encode the picture");
    }
}
