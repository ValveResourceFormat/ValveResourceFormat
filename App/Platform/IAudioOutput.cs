using ValveResourceFormat.Renderer.Audio;

namespace ValveResourceFormat.App.Platform;

/// <summary>Sound that goes to the default device of the system. One thread submits samples, and any thread can dispose the output.</summary>
internal interface IAudioOutput : IAudioDevice
{
    /// <summary>Error of the system when there was no device at the start, or null.</summary>
    string? DeviceError { get; }

    /// <summary>Number of submitted frames that the device has not taken yet. A frame has one sample for each channel.</summary>
    int QueuedFrames { get; }

    /// <summary>Drops the queued samples, and all that come later. Ends the wait of the submitting thread.</summary>
    /// <returns>Number of queued frames that were dropped.</returns>
    int Stop();

    /// <summary>Blocks until the device has taken all submitted samples.</summary>
    void Finish();
}
