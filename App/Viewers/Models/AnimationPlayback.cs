using ValveResourceFormat.App.Drawing;
using ValveResourceFormat.Renderer;
using ValveResourceFormat.ResourceTypes.ModelAnimation;

namespace ValveResourceFormat.App.Viewers;

/// <summary>Playback of the animation in an <see cref="AnimationController"/>. All methods are for the viewer thread.</summary>
internal sealed class AnimationPlayback
{
    private AnimationController Controller;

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

    /// <summary>Speed from 0 to 1, which is the normal one. Also counts for an animation graph.</summary>
    public ViewerValue<float> Speed { get; }

    /// <summary>Whether the animation is added to the bind pose.</summary>
    public ViewerValue<bool> IsAdditive { get; }

    /// <param name="values">Values of the viewer.</param>
    /// <param name="controller">Controller of the animation.</param>
    public AnimationPlayback(ViewerValues values, AnimationController controller)
    {
        Controller = controller;

        Animation = values.Add(() => Controller.ActiveAnimation);
        Autoplays = values.Add(() => IsPlaying, SetPlaying);
        Frame = values.Add(() => (float)Controller.Frame, frame => Controller.Frame = (int)frame, HoldFrame);
        Time = values.Add(GetTime);
        Speed = values.Add(() => Controller.FrametimeMultiplier, speed => Controller.FrametimeMultiplier = speed);
        IsAdditive = values.Add(() => Controller.ApplyAdditive, isOn => Controller.ApplyAdditive = isOn);
    }

    /// <summary>Goes on with the controller of another skeleton. Pause and speed stay.</summary>
    public void SetController(AnimationController controller)
    {
        controller.FrametimeMultiplier = Controller.FrametimeMultiplier;
        Controller = controller;
        UpdatePause();
    }

    /// <summary>Plays at normal speed from now on. Call once the controller has the new animation or graph, because each can have another player.</summary>
    public void Restart()
    {
        Controller.FrametimeMultiplier = 1f;
        SetPlaying(true);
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
