#if DEBUG
using System.Linq;
using System.Threading.Tasks;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.App.Sounds;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.Shell;

/// <summary>Position and waveform of a sound, and a button that opens the player.</summary>
internal sealed class GallerySound(Tab tab) : GalleryPage(tab, "Sound")
{
    /// <summary>Samples per second.</summary>
    private const int SampleRate = 8000;

    /// <summary>Length of the sound in samples.</summary>
    private const int SampleCount = 3 * SampleRate;

    private static readonly TimeSpan Length = TimeSpan.FromSeconds((double)SampleCount / SampleRate);

    /// <summary>Tone that gets louder and quieter three times.</summary>
    private static readonly SoundSamples Samples = new([.. Enumerable.Range(0, SampleCount).Select(GetSample)], Channels: 1, SampleRate);

    /// <summary>Position of all controls.</summary>
    private TimeSpan Position = Length * 0.4;

    private static float GetSample(int index) => 0.3f * MathF.Sin(index * 0.3f) * MathF.Sin(MathF.PI * 3 * index / SampleCount);

    protected override void Build(Ui ui)
    {
        using (ui.Group("Player"))
        {
            if (ui.Button("Open sound"))
            {
                Tab.App.ActiveTabs.Add(new Tab(Tab.App, "Sound", AppIcons.ForExtension("wav"), static (tab, _) => Task.FromResult<View>(new AudioView(tab, Samples))));
            }
        }

        using (ui.Group("Positions"))
        using (ui.Row(wraps: true, hasSpacing: true))
        {
            foreach (var state in GalleryState.WithoutPointer)
            {
                using (state.OpenNamed(ui))
                {
                    ui.TimeSlider("", ref Position, Length);
                }
            }
        }

        using (ui.Group("Waveform"))
        using (ui.Area(ListHeight))
        {
            ui.Waveform("Waveform", Samples.Peaks, ref Position, Length);
        }
    }
}
#endif
