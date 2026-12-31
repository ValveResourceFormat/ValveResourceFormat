using System.Threading;
using System.Threading.Tasks;
using ValveResourceFormat.App.Configuration;
using ValveResourceFormat.App.Platform;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Controls;

namespace ValveResourceFormat.App.Sounds;

/// <summary>Plays one sound at the volume of the settings. The device is open only while the sound plays. UI thread only.</summary>
/// <param name="platform">Platform that opens the device.</param>
/// <param name="samples">Sound to play.</param>
/// <param name="jobs">Owner of the job that plays, which gets the errors. The player closes the owner.</param>
internal sealed class AudioPlayer(IPlatform platform, SoundSamples samples, JobOwner jobs) : IAsyncDisposable
{
    /// <summary>Number of blocks that are submitted for a second of sound.</summary>
    private const int BlocksPerSecond = 100;

    /// <summary>Lock for the fields that the thread of <see cref="Feed"/> also uses.</summary>
    private readonly Lock StateLock = new();

    /// <summary>Job of <see cref="Feed"/> that plays, or null after a pause and at the end.</summary>
    private Job? Feeding;

    /// <summary>Output of <see cref="Feeding"/>, or null while no samples are queued.</summary>
    private IAudioOutput? Output;

    /// <summary>Frame that the output gets next.</summary>
    private int NextFrame;

    /// <summary>Target frame of the last seek or repeat.</summary>
    private int JumpTarget;

    /// <summary>Frame from which the last repeat jumped to <see cref="JumpTarget"/>, or null after a seek.</summary>
    private int? RepeatedFrom;

    /// <summary>Whether the log has the warning about a missing device.</summary>
    private bool HasWarned;

    /// <summary>Whether the sound repeats <see cref="SoundSamples.Loop"/>.</summary>
    public bool IsLooping
    {
        get => Volatile.Read(ref field);
        set => Volatile.Write(ref field, value);
    } = samples.HasLoop;

    public bool IsPlaying
    {
        get
        {
            lock (StateLock)
            {
                return Feeding is { Ended.IsCompleted: false };
            }
        }
    }

    public TimeSpan Length { get; } = GetTime(samples.FrameCount, samples.SampleRate);

    /// <summary>Waveform of the whole sound.</summary>
    public WaveformPeaks Peaks => samples.Peaks;

    /// <summary>Position that is heard now. After a seek, the position that was asked for.</summary>
    public TimeSpan Position
    {
        get
        {
            lock (StateLock)
            {
                return GetTime(GetHeardFrame(Output?.QueuedFrames ?? 0), samples.SampleRate);
            }
        }
    }

    private static TimeSpan GetTime(int frame, int sampleRate) => TimeSpan.FromSeconds((double)frame / sampleRate);

    /// <summary>Gets the frame that the device takes next.</summary>
    /// <param name="queuedFrames">Number of frames that the device has not taken yet.</param>
    private int GetHeardFrame(int queuedFrames)
    {
        var frame = NextFrame - queuedFrames;

        if (frame >= JumpTarget)
        {
            return frame;
        }

        if (RepeatedFrom is not { } end)
        {
            return JumpTarget;
        }

        // The end of the last round is still queued, or several rounds of a very short loop
        return end - (JumpTarget - frame) % (end - JumpTarget);
    }

    /// <summary>Plays from the current position, or from the start when that is the end.</summary>
    public void Play()
    {
        if (IsPlaying)
        {
            return;
        }

        if (NextFrame == samples.FrameCount)
        {
            SeekTo(0);
        }

        Feeding = jobs.Start("Play sound", job => job.RunLong(() => Feed(job.Token)));
    }

    /// <summary>Stops the sound at the position that is heard now.</summary>
    public void Pause()
    {
        lock (StateLock)
        {
            if (Feeding == null)
            {
                return;
            }

            Feeding.Cancel();
            Feeding = null;
            SeekTo(GetHeardFrame(Output?.Stop() ?? 0));
            Output = null;
        }
    }

    /// <summary>Goes to a position, or to the closest end of the sound. A sound that plays goes on from there.</summary>
    public void Seek(TimeSpan position)
    {
        var frame = Math.Round(position.TotalSeconds * samples.SampleRate);
        SeekTo((int)Math.Clamp(frame, 0, samples.FrameCount));
    }

    private void SeekTo(int frame)
    {
        lock (StateLock)
        {
            NextFrame = frame;
            JumpTarget = frame;
            RepeatedFrom = null;
        }
    }

    /// <summary>Gives the samples to the device until the end of the sound or a cancel.</summary>
    private void Feed(CancellationToken cancellationToken)
    {
        var thread = Thread.CurrentThread;
        var usualPriority = thread.Priority;

        // Only a few milliseconds are queued, and a busy app must not leave gaps
        thread.Priority = ThreadPriority.Highest;

        try
        {
            using var output = platform.OpenAudio(samples.SampleRate, samples.Channels);
            Feed(output, cancellationToken);
        }
        finally
        {
            thread.Priority = usualPriority;
        }
    }

    private void Feed(IAudioOutput output, CancellationToken cancellationToken)
    {
        lock (StateLock)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return;
            }

            Output = output;

            if (output.DeviceError != null && !HasWarned)
            {
                HasWarned = true;
                Log.Warn(nameof(AudioPlayer), $"No audio device available, sound playback disabled: {output.DeviceError}");
            }
        }

        var block = new float[Math.Max(samples.SampleRate / BlocksPerSecond, 1) * samples.Channels];

        while (true)
        {
            var length = TakeBlock(block, cancellationToken);

            if (length > 0)
            {
                output.SubmitSamples(block.AsSpan(0, length));
                continue;
            }

            output.Finish();

            if (TryEnd(cancellationToken))
            {
                return;
            }
        }
    }

    /// <summary>Copies the next samples at the current volume, and goes on behind them.</summary>
    /// <param name="block">Place for whole frames.</param>
    /// <param name="cancellationToken">Token of the job, which takes nothing after a cancel.</param>
    /// <returns>Number of samples, or 0 at the end of the sound.</returns>
    private int TakeBlock(Span<float> block, CancellationToken cancellationToken)
    {
        lock (StateLock)
        {
            var length = 0;

            while (length < block.Length && !cancellationToken.IsCancellationRequested)
            {
                var end = samples.FrameCount;

                if (IsLooping)
                {
                    (var start, end) = samples.Loop;

                    if (NextFrame >= end)
                    {
                        RepeatedFrom = NextFrame;
                        JumpTarget = start;
                        NextFrame = start;
                    }
                }

                var count = Math.Min((end - NextFrame) * samples.Channels, block.Length - length);

                if (count == 0)
                {
                    break;
                }

                samples.Values.AsSpan(NextFrame * samples.Channels, count).CopyTo(block[length..]);
                length += count;
                NextFrame += count / samples.Channels;
            }

            var volume = Settings.Config.Volume;

            foreach (ref var sample in block[..length])
            {
                sample *= volume;
            }

            return length;
        }
    }

    /// <summary>Gives up the output, unless the user has moved the position away from the end meanwhile.</summary>
    /// <returns>Whether the job has nothing to do any more.</returns>
    private bool TryEnd(CancellationToken cancellationToken)
    {
        lock (StateLock)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return true;
            }

            if (NextFrame < samples.FrameCount)
            {
                return false;
            }

            // Closing the device takes a while, in which the user can already play again
            Feeding = null;
            Output = null;
            return true;
        }
    }

    /// <summary>Ends the sound, and waits until the device is closed.</summary>
    public async ValueTask DisposeAsync()
    {
        Pause();
        await jobs.CloseAsync();
    }
}
