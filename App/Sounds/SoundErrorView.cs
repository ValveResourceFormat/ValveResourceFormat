using ValveResourceFormat.App.Main;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.Sounds;

/// <summary>View of a sound that can't be decoded, with the error in place of the player.</summary>
/// <param name="tab">Tab that owns the view.</param>
/// <param name="facts">Texts about the sound above the error.</param>
/// <param name="error">Error of the decoder.</param>
internal sealed class SoundErrorView(Tab tab, string[] facts, Exception error) : View(tab)
{
    private readonly ErrorPage ErrorContent = new(tab.App, tab.Jobs, error, tab.Context!.DisplayPath);

    public override void Build(Ui ui)
    {
        using (ui.Column(hasSpacing: true))
        {
            ui.Labels(facts);
        }

        ErrorContent.Build(ui);
    }
}
