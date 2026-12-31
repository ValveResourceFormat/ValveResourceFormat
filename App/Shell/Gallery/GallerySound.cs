#if DEBUG
using System.Linq;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.App.Shell;

/// <summary>Waveform, position and buttons of a sound in the <see cref="Gallery"/>.</summary>
internal static class GallerySound
{
    private static readonly TimeSpan Length = TimeSpan.FromSeconds(100);

    /// <summary>Tone that gets louder and quieter three times.</summary>
    private static readonly WaveformPeaks Peaks = WaveformPeaks.Create([.. Enumerable.Range(0, 10000).Select(GetSample)], channels: 1);

    private static TimeSpan Position = Length * 0.4;
    private static bool IsOn = true;

    private static float GetSample(int index) => MathF.Sin(index) * MathF.Sin(MathF.PI * 3 * index / 10000);

    public static void Build(Ui ui)
    {
        using (ui.Row())
        {
            // The row gives the waveform the height of the controls beside it
            ui.Waveform("Waveform", Peaks, ref Position, Length);

            using (ui.Column(hasSpacing: true))
            {
                ui.TimeSlider("Position", ref Position, Length);
                ui.NextLooks(new ControlLook(ControlState.Normal, HasFocusRing: true));
                ui.TimeSlider("Focused position", ref Position, Length);
                ui.Label($"{Position.TotalSeconds:00.00}", TextSize.Large, hasEqualDigits: true);

                using (ui.Row(hasSpacing: true))
                {
                    var icon = AppIcons.Icons["AudioRepeat"];

                    ui.ToggleButton("Switch", icon, ref IsOn);
                    ui.NextLooks(new ControlLook(ControlState.Pressed));
                    ui.ToggleButton("Pressed switch", icon, ref IsOn);

                    using (ui.Disable(true))
                    {
                        ui.ToggleButton("Disabled switch", icon, ref IsOn);
                    }
                }
            }
        }
    }
}
#endif
