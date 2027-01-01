using System.Linq;
using System.Threading.Tasks;
using ValveResourceFormat.App.Configuration;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.Renderer;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.Viewers;

/// <summary>Group "Camera" in the sidebar of a map, with the cameras that the user has saved in any map.</summary>
/// <param name="tab">Tab of the map.</param>
/// <param name="places">Places of the camera in the viewer.</param>
internal sealed class CameraGroup(Tab tab, CameraPlaces places)
{
    /// <summary>Value of <see cref="AppConfig.SavedCameras"/> that <see cref="SavedNames"/> was made from.</summary>
    private IReadOnlyDictionary<string, IReadOnlyList<float>>? SavedCameras;

    /// <summary>Texts of the dropdown, with a text for no cameras.</summary>
    private string[] SavedNames = [];

    /// <summary>Name of the selected camera, or null for the first one.</summary>
    private string? SelectedName;

    public void Build(Ui ui)
    {
        UpdateSavedNames();

        using (ui.Group("Camera"))
        {
            BuildSavedCameras(ui);
            BuildClipboard(ui);

            if (!places.MapCameras.Value.IsEmpty)
            {
                BuildMapCameras(ui);
            }
        }
    }

    /// <summary>Takes the cameras from the settings, which any view can have changed.</summary>
    private void UpdateSavedNames()
    {
        if (SavedCameras == Settings.Config.SavedCameras)
        {
            return;
        }

        SavedCameras = Settings.Config.SavedCameras;
        SavedNames = SavedCameras.Count == 0 ? ["(no saved cameras)"] : [.. SavedCameras.Keys];

        if (SelectedName != null && !SavedCameras.ContainsKey(SelectedName))
        {
            SelectedName = null;
        }
    }

    private void BuildSavedCameras(Ui ui)
    {
        var hasNone = SavedCameras!.Count == 0;
        var selected = SelectedName == null ? 0 : Array.IndexOf(SavedNames, SelectedName);

        using (ui.Disable(hasNone))
        {
            // All names of cameras begin the same
            if (ui.Dropdown("Saved Camera", ref selected, SavedNames, cutsStart: !hasNone))
            {
                SelectedName = SavedNames[selected];
            }
        }

        using (ui.Row(hasSpacing: true))
        {
            using (ui.Share(1.0 / 3))
            {
                if (ui.Button("Save"))
                {
                    tab.Jobs.Start("Save camera", SaveAsync);
                }
            }

            using (ui.Disable(hasNone))
            {
                using (ui.Share(1.0 / 3))
                {
                    if (ui.Button("Restore"))
                    {
                        places.Restore(SavedCameras[SavedNames[selected]]);
                    }
                }

                using (ui.Share(1.0 / 3))
                {
                    if (ui.Button("Delete"))
                    {
                        Settings.RemoveCamera(SavedNames[selected]);
                        tab.App.SaveSettings();
                    }
                }
            }
        }
    }

    private void BuildClipboard(Ui ui)
    {
        using (ui.Column("Clipboard:", namesControls: false))
        using (ui.Row(hasSpacing: true))
        {
            using (ui.Share(0.5))
            {
                if (ui.Button("setpos"))
                {
                    tab.Jobs.Start("Read clipboard", SetPositionAsync);
                }
            }

            using (ui.Share(0.5))
            {
                if (ui.Button("getpos"))
                {
                    tab.Jobs.Start("Copy position", CopyPositionAsync);
                }
            }
        }
    }

    private void BuildMapCameras(Ui ui)
    {
        using (ui.Column("Map Camera:"))
        {
            var cameras = places.MapCameras.Value;
            var chosen = 0;

            if (ui.Dropdown(string.Empty, ref chosen, cameras.Items))
            {
                places.GoTo(cameras.GetTransform(chosen));
            }
        }
    }

    private async Task SaveAsync(Job job)
    {
        Settings.AddCamera(await job.Wait(places.GetSavedValues()));
        tab.App.SaveSettings();
    }

    private async Task CopyPositionAsync(Job job)
    {
        var command = await job.Wait(places.GetSetPosCommand());
        await job.Wait(tab.App.Platform.SetClipboardText(command));
    }

    private async Task SetPositionAsync(Job job)
    {
        var text = await job.Wait(tab.App.Platform.GetClipboardText());

        if (!Camera.TryParseSetPosCommand(text, out var location, out var angles))
        {
            Log.Error(nameof(CameraGroup), "Failed to find setpos in clipboard text.");
            return;
        }

        places.MoveTo(location, angles);
    }
}
