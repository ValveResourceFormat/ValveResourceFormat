using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ValveResourceFormat.App.Configuration;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.App.Sounds;
using ValveResourceFormat.ResourceTypes;
using ValveResourceFormat.UI.Base;

namespace ValveResourceFormat.App.FileTypes;

/// <summary>Opens the sound of a compiled file.</summary>
internal static class ResourceSound
{
    /// <summary>Decodes the whole sound, and creates the view with the player or with the error of the decoder.</summary>
    /// <param name="tab">Tab that owns the view.</param>
    /// <param name="sound">Sound with streaming data.</param>
    /// <param name="job">Job that loads the view.</param>
    public static async Task<View> OpenAsync(Tab tab, Sound sound, Job job)
    {
        string[] facts = [.. sound.GetInfoRows().Select(static row => $"{row.Label}: {row.Value}")];

        try
        {
            var samples = await job.RunLong(() => Decode(sound, job.Token));
            return new AudioView(tab, samples, facts);
        }
        catch (Exception e) when (!job.IsCancelled)
        {
            Log.Error(nameof(ResourceSound), $"Failed to decode \"{tab.Context!.DisplayPath}\": {e}");
            UpdateChecker.OnErrorShown();
            return new SoundErrorView(tab, facts, e);
        }
    }

    private static SoundSamples Decode(Sound sound, CancellationToken cancellationToken)
    {
        using var stream = sound.GetSoundStream();

        var samples = sound.SoundType == Sound.AudioFileType.MP3
            ? SoundDecoder.DecodeMp3(stream, cancellationToken)
            : SoundDecoder.DecodeWav(stream, cancellationToken);

        return samples with { LoopStart = sound.LoopStart, LoopEnd = sound.LoopEnd };
    }
}
