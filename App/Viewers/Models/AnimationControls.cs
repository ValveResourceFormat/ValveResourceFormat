using ValveResourceFormat.ResourceTypes.ModelAnimation;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.Viewers;

/// <summary>Controls for an animation in the group "Animation" of the sidebar.</summary>
internal static class AnimationControls
{
    /// <summary>Builds the texts, sliders and check boxes for the animation that plays. Disables them in the bind pose.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="playback">Playback of the animation.</param>
    /// <param name="rootMotion">Root motion of the animation.</param>
    public static void Build(Ui ui, AnimationPlayback playback, ModelRootMotion rootMotion)
    {
        var animation = playback.Animation.Value;

        if (animation != null)
        {
            using (ui.Column())
            {
                ui.Label($"Frame: {playback.Frame.Value + 1,4} / {animation.FrameCount}", hasEqualDigits: true);
                ui.Label($"Time: {playback.Time.Value:F2} / {animation.Duration:F2}", hasEqualDigits: true);
                ui.Label($"FPS: {animation.Fps:F2}", hasEqualDigits: true);
            }
        }

        var hasRootMotion = animation?.HasMovementData() ?? false;

        // Sequences of a model can lack the mark of an additive one
        var canBeAdditive = animation is SequenceAnimation or { IsAdditive: true };

        using (ui.Disable(animation == null))
        {
            ui.Checkbox("Autoplay", playback.Autoplays);
            ui.Slider("Animation Frame", playback.Frame, 0, animation?.CycleFrames ?? 0, step: 1);
            ui.Slider("Animation Speed", playback.Speed, 0, 1);
        }

        using (ui.Disable(!hasRootMotion))
        {
            ui.Checkbox("Show Root Motion", rootMotion.IsShown);
        }

        using (ui.Disable(!canBeAdditive))
        {
            ui.Checkbox("Additive (over bind pose)", playback.IsAdditive);
        }
    }
}
