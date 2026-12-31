using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;
using SDL;
using static SDL.SDL3;

namespace ValveResourceFormat.App.Platform;

/// <summary>
/// Stream of SDL on the default device, which SDL moves when another device becomes the default one.
/// Without a device, the samples are dropped at the speed of the sound until there is one.
/// </summary>
internal sealed unsafe class SdlAudioOutput : IAudioOutput
{
    /// <summary>Shortest sound to keep queued. The queue is longer for a device that takes more at once.</summary>
    private static readonly TimeSpan MixAhead = TimeSpan.FromMilliseconds(25);

    /// <summary>Time between two attempts to open a device.</summary>
    private static readonly TimeSpan RetryInterval = TimeSpan.FromSeconds(1);

    /// <summary>Lock for <see cref="Stream"/>. The callback of SDL must not take it, because SDL holds the lock of the stream then.</summary>
    private readonly Lock StreamLock = new();

    /// <summary>Set each time that the device takes samples, and by <see cref="Stop"/>.</summary>
    [SuppressMessage("Usage", "CA2213:Disposable fields should be disposed", Justification = "The submitting thread can still wait")]
    private readonly AutoResetEvent Taken = new(false);

    /// <summary>Reference to this object for the callback of SDL.</summary>
    private GCHandle Handle;

    /// <summary>Stream with a device, or null without one.</summary>
    private SDL_AudioStream* Stream;

    /// <summary>Number of bytes that the device took at once the last time.</summary>
    private volatile int TakenSize;

    /// <summary>Time at which all dropped samples would have been played, as of <see cref="Now"/>.</summary>
    private TimeSpan DroppedUntil;

    /// <summary>Time of the last attempt to open a device, as of <see cref="Now"/>.</summary>
    private TimeSpan LastAttempt;

    /// <summary>Whether SDL can play the format on any device.</summary>
    private readonly bool IsFormatSupported;

    /// <summary>Whether all further samples are dropped.</summary>
    private volatile bool IsStopped;

    public int SampleRate { get; }

    public int Channels { get; }

    public string? DeviceError { get; }

    private int FrameSize => Channels * sizeof(float);

    private SDL_AudioSpec Format => new() { format = SDL_AUDIO_F32, channels = Channels, freq = SampleRate };

    /// <summary>Monotonic time since an arbitrary fixed point.</summary>
    private static TimeSpan Now => Stopwatch.GetElapsedTime(0);

    public int QueuedFrames
    {
        get
        {
            lock (StreamLock)
            {
                if (Stream != null)
                {
                    return SDL_GetAudioStreamQueued(Stream) / FrameSize;
                }

                var rest = DroppedUntil - Now;
                return rest > TimeSpan.Zero ? (int)(rest.TotalSeconds * SampleRate) : 0;
            }
        }
    }

    /// <param name="sampleRate">Sample rate in hertz.</param>
    /// <param name="channels">Number of channels. SDL mixes them down for a device with fewer.</param>
    /// <param name="startError">Reason why SDL could not start audio, or null.</param>
    public SdlAudioOutput(int sampleRate, int channels, string? startError)
    {
        SampleRate = sampleRate;
        Channels = channels;
        Handle = GCHandle.Alloc(this);

        var formatError = CheckFormat();
        IsFormatSupported = formatError == null;
        DeviceError = startError ?? formatError ?? Open();
    }

    /// <summary>Creates a stream without a device, which fails for a format that SDL refuses.</summary>
    /// <returns>Error of SDL, or null after a success.</returns>
    private string? CheckFormat()
    {
        var format = Format;
        var stream = SDL_CreateAudioStream(&format, &format);

        if (stream == null)
        {
            return SDL_GetError();
        }

        SDL_DestroyAudioStream(stream);
        return null;
    }

    /// <summary>Opens the default device, unless there is none. Only the constructor and the submitting thread call this.</summary>
    /// <returns>Error, or null after a success.</returns>
    private string? Open()
    {
        LastAttempt = Now;

        // SDL also opens a stream on a lost device, but nothing would ever take the samples
        var count = 0;
        SDL_free(SDL_GetAudioPlaybackDevices(&count));

        if (count == 0)
        {
            return "No playback device found";
        }

        // Without the lock, because Windows can take seconds
        var format = Format;
        var stream = SDL_OpenAudioDeviceStream(SDL_AUDIO_DEVICE_DEFAULT_PLAYBACK, &format, &OnTake, GCHandle.ToIntPtr(Handle));

        if (stream == null)
        {
            return SDL_GetError();
        }

        lock (StreamLock)
        {
            if (!IsStopped)
            {
                Stream = stream;

                // SDL opens the stream paused, and calls nothing until here
                SDL_ResumeAudioStreamDevice(stream);
                return null;
            }
        }

        SDL_DestroyAudioStream(stream);
        return null;
    }

    /// <summary>Called on a thread of SDL before the device takes samples.</summary>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnTake(nint handle, SDL_AudioStream* stream, int missingSize, int size)
    {
        var output = (SdlAudioOutput)GCHandle.FromIntPtr(handle).Target!;
        output.TakenSize = size;
        output.Taken.Set();
    }

    /// <summary>Queues samples, and then blocks while enough are queued.</summary>
    public void SubmitSamples(ReadOnlySpan<float> samples)
    {
        if (Stream == null && !IsStopped && IsFormatSupported && Now - LastAttempt > RetryInterval)
        {
            Open();
        }

        Queue(samples);

        // The callback comes before the device takes the samples, so one more portion has to be queued
        var takenFrames = 2 * TakenSize / FrameSize;
        WaitUntilQueued(Math.Max((int)(MixAhead.TotalSeconds * SampleRate), takenFrames));
    }

    private void Queue(ReadOnlySpan<float> samples)
    {
        lock (StreamLock)
        {
            if (IsStopped)
            {
                return;
            }

            if (Stream == null)
            {
                var now = Now;
                var start = DroppedUntil > now ? DroppedUntil : now;
                DroppedUntil = start + TimeSpan.FromSeconds((double)samples.Length / Channels / SampleRate);
                return;
            }

            fixed (float* data = samples)
            {
                SDL_PutAudioStreamData(Stream, (nint)data, samples.Length * sizeof(float));
            }
        }
    }

    public int Stop()
    {
        lock (StreamLock)
        {
            IsStopped = true;
            Taken.Set();

            if (Stream == null)
            {
                return QueuedFrames;
            }

            // The device must not take samples between the count and the end of the queue
            SDL_LockAudioStream(Stream);
            var frames = QueuedFrames;
            SDL_ClearAudioStream(Stream);
            SDL_UnlockAudioStream(Stream);
            return frames;
        }
    }

    public void Finish()
    {
        lock (StreamLock)
        {
            if (Stream != null)
            {
                // Without this, the last samples stay queued when SDL converts the sample rate
                SDL_FlushAudioStream(Stream);
            }
        }

        WaitUntilQueued(0);
    }

    /// <summary>Blocks until at most this many frames are queued, or until <see cref="Stop"/>.</summary>
    private void WaitUntilQueued(int frames)
    {
        while (!IsStopped)
        {
            var excess = QueuedFrames - frames;

            if (excess <= 0)
            {
                return;
            }

            // The device can also take the samples without a callback, such as between the two checks
            Taken.WaitOne((int)Math.Ceiling(1000.0 * excess / SampleRate));
        }
    }

    public void Dispose()
    {
        lock (StreamLock)
        {
            if (!Handle.IsAllocated)
            {
                return;
            }

            Stop();

            // Also closes the device of the stream, and waits for the callback
            SDL_DestroyAudioStream(Stream);
            Stream = null;
            Handle.Free();
        }
    }
}
