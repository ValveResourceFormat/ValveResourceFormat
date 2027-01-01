using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Slider for the frame of an animation, where each frame has the same part of the width.</summary>
public static class FrameSliderControl
{
    /// <summary>State of a slider whose <see cref="SliderControl.State.Number"/> is the index of a frame. The right end is the end of the last frame, which nobody can choose.</summary>
    private sealed class State : SliderControl.State
    {
        protected override void DragTo(double number) => Choose(number);

        protected override void Choose(double number) => Number.Choose(Math.Min(Math.Floor(number), Number.Largest - 1));
    }

    /// <summary>Shows a slider for the frame of an animation, which takes a share of the free width. An arrow key goes to the frame beside.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="name">Name for the tooltip and automation.</param>
    /// <param name="frame">Index of the frame, replaced after each change by the user.</param>
    /// <param name="frameCount">Number of frames. The knob stays at the left end without any.</param>
    /// <returns>Whether the user changed the frame.</returns>
    public static bool FrameSlider(this Ui ui, string name, ref int frame, int frameCount, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var slider = Add(ui, name, frameCount, file, line);
        return slider.Number.Update(ref frame, slider.IsHeld);
    }

    /// <inheritdoc cref="FrameSlider(Ui, string, ref int, int, string, int)"/>
    public static void FrameSlider(this Ui ui, string name, IValue<int> frame, int frameCount, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var slider = Add(ui, name, frameCount, file, line);
        slider.Number.Update(frame, slider.IsHeld);
    }

    private static State Add(Ui ui, string name, int frameCount, string file, int line)
    {
        var slider = SliderControl.Add<State>(ui, name, SliderControl.Style, file, line);
        slider.Number.SetRange(0, frameCount, step: 1);
        return slider;
    }
}
