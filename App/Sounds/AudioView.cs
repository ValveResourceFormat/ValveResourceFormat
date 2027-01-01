using System.Threading.Tasks;
using ValveResourceFormat.App.Configuration;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.Sounds;

/// <summary>View that plays a sound in the whole tab. Starts by itself only in a quick preview, and goes on while the tab is hidden.</summary>
/// <param name="tab">Tab that owns the view.</param>
/// <param name="samples">Sound to play.</param>
/// <param name="facts">Texts about the sound above the player, or null for none.</param>
internal sealed class AudioView(Tab tab, SoundSamples samples, string[]? facts = null) : View(tab)
{
    public AudioPlayer Player { get; } = new(tab.App.Platform, samples, tab.App.CreateJobOwner(() => tab.ReportedPath));

    public override KeyHint[] KeyHints => AudioControls.KeyHints;

    public override void Start()
    {
        if (Settings.PlaysPreviewedSounds.Value)
        {
            Player.Play();
        }
    }

    public override void Stop() => Player.Pause();

    public override void Build(Ui ui) => ui.AudioPlayer(Player, facts);

    public override async ValueTask DisposeAsync()
    {
        await Player.DisposeAsync();
        await base.DisposeAsync();
    }
}
