using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using ValveKeyValue;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.App.Platform;
using ValveResourceFormat.Blocks;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.FileTypes;

/// <summary>View that saves the key values of a block as a file, in place of their text.</summary>
/// <param name="tab">Tab that owns the view.</param>
/// <param name="block">Block of the file.</param>
/// <param name="data">Key values of the block.</param>
internal sealed class LargeBlockView(Tab tab, Block block, KVDocument data) : View(tab)
{
    private static readonly FileType[] FileTypes = [new("KeyValues3 (*.kv3)", "kv3"), FileType.All];

    private readonly string Message = string.Create(CultureInfo.InvariantCulture, $"The {block.Type} block is {block.Size:N0} bytes, which is too large to display as text.");

    /// <summary>Task of the last save, or null.</summary>
    private AppTask? Saving;

    public override void Build(Ui ui)
    {
        using (ui.Scroll("Message", isCentered: true))
        {
            ui.NextMaxWidth(ErrorPage.LargestWidth);

            using (ui.Column(hasLargeSpacing: true))
            {
                using (ui.Column())
                {
                    ui.Label(Message, wraps: true);
                    ui.Label("Save it as a text file instead.", wraps: true);
                }

                using (ui.Row())
                using (ui.Disable(Saving is { HasEnded: false }))
                {
                    ui.NextIsMain();

                    if (ui.Button("Save as text…"))
                    {
                        Tab.Jobs.Start("Save block", SaveAsync);
                    }
                }
            }
        }
    }

    private async Task SaveAsync(Job job)
    {
        var suggestedName = $"{Path.GetFileNameWithoutExtension(block.Resource.FileName)}_{block.Type}.kv3";

        if (await AppFileDialogs.SaveFile(Tab.App, job, "Save block as text", suggestedName, FileTypes) is { } file)
        {
            StartTask(file.Path);
        }
    }

    // The serializer can't be cancelled
    private void StartTask(string path)
        => Saving = Tab.App.StartTask("Saving block…", path, Tab.Context, (_, job) => job.RunLong(() => Write(path)), canCancel: false);

    private void Write(string path)
    {
        using var stream = File.Create(path);
        KVSerializer.Create(KVSerializationFormat.KeyValues3Text).Serialize(stream, data);
        Log.Info(nameof(Resource), $"Saved {block.Type} block to \"{Path.GetFileName(path)}\"");
    }
}
