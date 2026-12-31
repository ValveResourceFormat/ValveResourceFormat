using System.Threading.Tasks;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.Sounds;

/// <summary>View that plays a sound in the whole tab. Never starts by itself, and goes on while the tab is hidden.</summary>
/// <param name="tab">Tab that owns the view.</param>
/// <param name="samples">Sound to play.</param>
internal sealed class AudioView(Tab tab, SoundSamples samples) : View(tab)
{
    public AudioPlayer Player { get; } = new(tab.App.Platform, samples, tab.App.CreateJobOwner(() => tab.Context?.DisplayPath));

    public override void Build(Ui ui) => ui.AudioPlayer(Player);

    public override async ValueTask DisposeAsync()
    {
        await Player.DisposeAsync();
        await base.DisposeAsync();
    }
}
