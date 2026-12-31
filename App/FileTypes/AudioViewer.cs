using System.Threading;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.App.Sounds;

namespace ValveResourceFormat.App.FileTypes;

/// <summary>Viewer for sound files that are no resources.</summary>
/// <param name="samples">Whole sound, so that the file is not held open.</param>
internal sealed class AudioViewer(SoundSamples samples) : IViewer
{
    /// <summary>First four bytes of a WAV file, "RIFF".</summary>
    private const uint WavMagic = 0x46464952;

    private static bool IsMp3(string fileName) => fileName.EndsWith(".mp3", StringComparison.OrdinalIgnoreCase);

    public static bool IsAccepted(uint magic, string fileName)
        => IsMp3(fileName) || (magic == WavMagic && fileName.EndsWith(".wav", StringComparison.OrdinalIgnoreCase));

    /// <summary>Decodes the whole file.</summary>
    /// <param name="vrfGuiContext">Context of the file, which other programs may change meanwhile.</param>
    /// <param name="cancellationToken">Token that stops the load.</param>
    public static AudioViewer Load(VrfGuiContext vrfGuiContext, CancellationToken cancellationToken)
    {
        using var stream = vrfGuiContext.OpenFile();

        var samples = IsMp3(vrfGuiContext.FileName)
            ? SoundDecoder.DecodeMp3(stream, cancellationToken)
            : SoundDecoder.DecodeWav(stream, cancellationToken);

        return new AudioViewer(samples);
    }

    public View CreateView(Tab tab) => new AudioView(tab, samples);
}
