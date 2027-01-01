using ValveResourceFormat.App.Drawing;
using ValveResourceFormat.Renderer;
using ValveResourceFormat.ResourceTypes.ModelAnimation;

namespace ValveResourceFormat.App.Viewers;

/// <summary>Playback of the animation in an <see cref="AnimationController"/>. All methods are for the viewer thread.</summary>
internal sealed class AnimationPlayback
{
    private readonly AnimationController Controller;

    /// <summary>Whether the animation plays while the user doesn't hold the <see cref="Frame"/>, published as <see cref="Autoplays"/>.</summary>
    private bool IsPlaying = true;

    /// <summary>Whether the user holds the slider of the <see cref="Frame"/>.</summary>
    private bool IsFrameHeld;

    /// <summary>Animation that plays, or null in the bind pose.</summary>
    public ViewerValue<AnimationBase?> Animation { get; }

    /// <summary>Whether the animation plays by itself. Stays on while the user holds the <see cref="Frame"/>.</summary>
    public ViewerValue<bool> Autoplays { get; }

    /// <summary>Nearest whole frame, from 0 to <see cref="AnimationBase.CycleFrames"/>.</summary>
    public ViewerValue<float> Frame { get; }

    /// <summary>Time in the current loop in seconds.</summary>
    public ViewerValue<float> Time { get; }

    /// <summary>Speed from 0 to 1, which is the normal one.</summary>
    public ViewerValue<float> Speed { get; }

    /// <summary>Whether the animation is added to the bind pose.</summary>
    public ViewerValue<bool> IsAdditive { get; }

    /// <param name="values">Values of the viewer.</param>
    /// <param name="controller">Controller of the animation.</param>
    public AnimationPlayback(ViewerValues values, AnimationController controller)
    {
        Controller = controller;

        Animation = values.Add(() => controller.ActiveAnimation);
        Autoplays = values.Add(() => IsPlaying, SetPlaying);
        Frame = values.Add(() => (float)controller.Frame, frame => controller.Frame = (int)frame, HoldFrame);
        Time = values.Add(GetTime);
        Speed = values.Add(() => controller.FrametimeMultiplier, speed => controller.FrametimeMultiplier = speed);
        IsAdditive = values.Add(() => controller.ApplyAdditive, isOn => controller.ApplyAdditive = isOn);
    }

    private void SetPlaying(bool isPlaying)
    {
        IsPlaying = isPlaying;
        UpdatePause();
    }

    private void HoldFrame(bool isHeld)
    {
        IsFrameHeld = isHeld;
        UpdatePause();
    }

    private void UpdatePause() => Controller.IsPaused = !IsPlaying || IsFrameHeld;

    private float GetTime()
        => Controller.ActiveAnimation is { } animation ? animation.GetCycleFraction(Controller.Time) * animation.Duration : 0f;
}
