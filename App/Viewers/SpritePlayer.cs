using ValveResourceFormat.App.Drawing;
using static ValveResourceFormat.ResourceTypes.Texture;

namespace ValveResourceFormat.App.Viewers;

/// <summary>Current frame of a sprite sheet, which plays with the time of the viewer. Viewer thread only, except for the values.</summary>
internal sealed class SpritePlayer
{
    public SpritesheetData Sheet { get; }

    /// <summary>Callback that moves the picture to the middle.</summary>
    private readonly Action CenterPicture;

    private int SequenceIndex;
    private int FrameIndex;
    private SpriteSpeed ChosenSpeed = new(Part: 0.25f, IsInFrames: false);
    private bool IsPlaying = true;
    private bool IsLooping = true;

    /// <summary>Whether the user holds the slider of the frame.</summary>
    private bool IsHeld;

    /// <summary>Time in the sequence, which goes up to <see cref="SpritesheetData.Sequence.EffectiveTotalTime"/>.</summary>
    private float Position;

    /// <summary>Speed since the last <see cref="Update"/>, or 0 after a choice of the user.</summary>
    private float LastSpeed;

    /// <summary>Index of the sequence. Another one starts with the first frame.</summary>
    public ViewerValue<int> Sequence { get; }

    /// <summary>Index of the frame in the sequence. The animation pauses while the value is held, and goes on from the start of the frame.</summary>
    public ViewerValue<int> Frame { get; }

    /// <summary>Number of frames in the sequence.</summary>
    public ViewerValue<int> FrameCount { get; }

    /// <summary>Number of <see cref="DisplayMode"/>.</summary>
    public ViewerValue<int> Display { get; }

    public ViewerValue<SpriteSpeed> Speed { get; }

    public ViewerValue<bool> Autoplays { get; }

    /// <summary>Whether the sequence starts over after the last frame, or else stays there.</summary>
    public ViewerValue<bool> Loops { get; }

    private SpritesheetData.Sequence CurrentSequence => Sheet.Sequences[SequenceIndex];

    /// <summary>How the picture shows <see cref="Image"/>.</summary>
    public SpriteDisplay DisplayMode { get; private set; } = SpriteDisplay.OutlinedFrame;

    /// <summary>First image of the frame, or null for a frame without one.</summary>
    public SpritesheetData.Sequence.Frame.Image? Image
    {
        get
        {
            var frames = CurrentSequence.Frames;
            return frames.Length > 0 && frames[FrameIndex].Images is [var image, ..] ? image : null;
        }
    }

    /// <summary>Time in the sequence that passes in a second.</summary>
    private float CurrentSpeed => ChosenSpeed.IsInFrames ? ChosenSpeed.Rate : ChosenSpeed.Rate * CurrentSequence.EffectiveTotalTime;

    private bool IsRunning => IsPlaying && !IsHeld && CurrentSequence.Frames.Length > 1 && CurrentSpeed > 0;

    /// <summary>Time from the last <see cref="Update"/> until another frame shows, or null when none will.</summary>
    public TimeSpan? TimeUntilChange
    {
        get
        {
            if (!IsRunning)
            {
                return null;
            }

            var sequence = CurrentSequence;
            var end = sequence.EffectiveTotalTime;
            var isLast = FrameIndex == sequence.Frames.Length - 1;
            var frameEnd = isLast ? end : sequence.GetFrameStartTime(FrameIndex + 1);

            // Frames behind this one can have no time, so look at the one that shows after the end
            if (frameEnd >= end)
            {
                var positionAfterEnd = IsLooping ? 0 : end;

                if (sequence.GetFrameAtPosition(positionAfterEnd).Frame == FrameIndex)
                {
                    return null;
                }

                frameEnd = end;
            }

            return TimeSpan.FromSeconds((frameEnd - Position) / CurrentSpeed);
        }
    }

    /// <param name="sheet">Sprite sheet with at least one sequence.</param>
    /// <param name="values">Values of the viewer.</param>
    /// <param name="centerPicture">Callback that moves the picture to the middle, after another sequence or display.</param>
    public SpritePlayer(SpritesheetData sheet, ViewerValues values, Action centerPicture)
    {
        Sheet = sheet;
        CenterPicture = centerPicture;

        Sequence = values.Add(() => SequenceIndex, ChooseSequence);
        Frame = values.Add(() => FrameIndex, ChooseFrame, isHeld => IsHeld = isHeld);
        FrameCount = values.Add(() => CurrentSequence.Frames.Length);
        Display = values.Add(() => (int)DisplayMode, ChooseDisplay);
        Speed = values.Add(() => ChosenSpeed, speed => ChosenSpeed = speed);
        Autoplays = values.Add(() => IsPlaying, isPlaying => IsPlaying = isPlaying);
        Loops = values.Add(() => IsLooping, isLooping => IsLooping = isLooping);
    }

    private void ChooseSequence(int index)
    {
        SequenceIndex = index;
        ChooseFrame(0);
        CenterPicture();
    }

    private void ChooseFrame(int index)
    {
        // The sequence can have changed after the choice, and can have no frames
        var lastFrame = Math.Max(0, CurrentSequence.Frames.Length - 1);
        FrameIndex = Math.Min(index, lastFrame);
        Position = CurrentSequence.GetFrameStartTime(FrameIndex);
        LastSpeed = 0;
    }

    private void ChooseDisplay(int index)
    {
        DisplayMode = (SpriteDisplay)index;
        CenterPicture();
    }

    /// <summary>Lets time pass, which counts with the speed from before the last changes.</summary>
    /// <param name="time">Time in seconds.</param>
    public void Update(float time)
    {
        if (!IsRunning)
        {
            LastSpeed = 0;
            return;
        }

        var sequence = CurrentSequence;
        var end = sequence.EffectiveTotalTime;
        Position += time * LastSpeed;
        Position = IsLooping ? Position % end : Math.Min(Position, end);
        LastSpeed = CurrentSpeed;

        FrameIndex = sequence.GetFrameAtPosition(Position).Frame;

        var hasEnded = !IsLooping && sequence.GetFrameAtPosition(end).Frame == FrameIndex;

        if (hasEnded)
        {
            // Looping then goes on with the first frame
            Position = end;
        }
    }
}
