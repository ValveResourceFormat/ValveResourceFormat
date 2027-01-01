using System.IO;
using System.Threading.Tasks;
using ValveResourceFormat.Renderer.Audio.Decoders;

namespace Tests.Renderer
{
    public class Mp3DecoderTest
    {
        private sealed class SampleList : IPcm16Sink
        {
            public List<float> Samples { get; } = [];

            public void SetFormat(int channels, int sampleRate, long estimatedSourceSamples) { }
            public void Write(ReadOnlySpan<float> samples) => Samples.AddRange(samples);
        }

        /// <summary>The source of the file has a click at sample 1000 of 2500, and a tone in the last 100.</summary>
        [Test]
        public async Task SamplesAreWhereTheEncoderTookThem()
        {
            var file = await File.ReadAllBytesAsync(TestFixtures.Path("click.mp3"));
            var sink = new SampleList();
            Mp3Decoder.Decode(file, file.Length, sink, out _);

            await Assert.That(sink.Samples).Count().IsEqualTo(2500);
            await Assert.That(sink.Samples.FindIndex(IsLoud)).IsEqualTo(1000);
            await Assert.That(sink.Samples.FindLastIndex(IsLoud)).IsEqualTo(2499);

            static bool IsLoud(float sample) => MathF.Abs(sample) > 0.3f;
        }
    }
}
