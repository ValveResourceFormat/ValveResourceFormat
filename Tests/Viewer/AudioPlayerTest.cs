using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ValveResourceFormat.App.Configuration;
using ValveResourceFormat.App.Platform;
using ValveResourceFormat.App.Sounds;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Controls;

namespace Tests.Viewer
{
    [NotInParallel(nameof(Settings))]
    public sealed class AudioPlayerTest : IDisposable
    {
        private const int SampleRate = 1000;

        private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

        /// <summary>Output that notes the frames of a mono sound, and stops to take them at a limit.</summary>
        private sealed class Output(int limit) : IAudioOutput
        {
            private readonly ManualResetEventSlim Released = new();
            private readonly TaskCompletionSource FullSource = new(TaskCreationOptions.RunContinuationsAsynchronously);

            /// <summary>Submitted frames, each as the value of its sample at full volume.</summary>
            public List<int> Frames { get; } = [];

            /// <summary>Task that ends when the limit is reached.</summary>
            public Task Full => FullSource.Task;

            public int SampleRate => AudioPlayerTest.SampleRate;

            public int Channels => 1;

            public string? DeviceError => null;

            public int QueuedFrames { get; set; }

            public void SubmitSamples(ReadOnlySpan<float> samples)
            {
                foreach (var sample in samples)
                {
                    Frames.Add((int)MathF.Round(sample / Settings.Config.Volume));
                }

                if (Frames.Count >= limit)
                {
                    FullSource.TrySetResult();
                    Released.Wait(Timeout);
                }
            }

            public int Stop()
            {
                Released.Set();
                return QueuedFrames;
            }

            public void Finish()
            {
            }

            public void Dispose() => Released.Dispose();
        }

        private readonly QueueThread UiThread = new();
        private readonly TestPlatform Platform = new();

        public void Dispose() => UiThread.Dispose();

        /// <summary>Creates a sound of 100 frames, whose samples are their frame numbers.</summary>
        private static SoundSamples CreateSound(int loopStart, int loopEnd)
            => new([.. Enumerable.Range(0, 100).Select(static frame => (float)frame)], Channels: 1, SampleRate) { LoopStart = loopStart, LoopEnd = loopEnd };

        /// <summary>Describes frames as ranges that follow each other.</summary>
        private static string FormatRanges(List<int> frames)
        {
            var ranges = new List<string>();
            var start = 0;

            for (var i = 1; i <= frames.Count; i++)
            {
                if (i == frames.Count || frames[i] != frames[i - 1] + 1)
                {
                    ranges.Add($"{frames[start]}-{frames[i - 1]}");
                    start = i;
                }
            }

            return string.Join(' ', ranges);
        }

        private Task<bool> Run(Action work) => UiThread.Queue.Run(() =>
        {
            work();
            return true;
        });

        [Test]
        [Arguments(-5, 60, "0-99")]
        [Arguments(20, 50, "0-49 20-49 20-49 20-49 20-49 20-49")]
        [Arguments(75, 0, "0-99 75-99 75-99 75-99 75-99")]
        [Arguments(75, 300, "0-99 75-99 75-99 75-99 75-99")]
        [Arguments(0, 0, "0-99 0-99")]
        public async Task MarkersDecideWhatRepeats(int loopStart, int loopEnd, string expected)
        {
            using var output = new Output(limit: 200);
            Platform.MakeAudioOutput = () => output;
            await using var player = new AudioPlayer(Platform, CreateSound(loopStart, loopEnd), new JobOwner());
            var isLooping = player.IsLooping;

            await Run(player.Play);

            if (isLooping)
            {
                await output.Full.WaitAsync(Timeout);
                await Run(player.Pause);
            }

            await WaitUntilStopped(player);

            await Assert.That(FormatRanges(output.Frames)).IsEqualTo(expected);
        }

        /// <summary>Waits until a sound has ended, and closes the player on its own thread.</summary>
        private async Task WaitUntilStopped(AudioPlayer player)
        {
            while (await UiThread.Queue.Run(() => player.IsPlaying).WaitAsync(Timeout))
            {
                await Task.Delay(1);
            }

            await UiThread.Queue.Run(() => player.DisposeAsync().AsTask()).Unwrap().WaitAsync(Timeout);
        }

        [Test]
        [Arguments(30, 5, 25)]
        [Arguments(50, 0, 50)]
        [Arguments(60, 10, 20)]
        [Arguments(60, 15, 45)]
        [Arguments(140, 45, 35)]
        public async Task PositionIsWhatTheDeviceHasTaken(int submittedFrames, int queuedFrames, int expected)
        {
            using var output = new Output(submittedFrames) { QueuedFrames = queuedFrames };
            Platform.MakeAudioOutput = () => output;
            await using var player = new AudioPlayer(Platform, CreateSound(loopStart: 20, loopEnd: 50), new JobOwner());

            await Run(player.Play);
            await output.Full.WaitAsync(Timeout);
            var playing = await UiThread.Queue.Run(() => player.Position);
            await Run(player.Pause);
            var paused = await UiThread.Queue.Run(() => player.Position);

            await Run(() => player.Seek(TimeSpan.FromMilliseconds(7)));
            var sought = await UiThread.Queue.Run(() => player.Position);
            await WaitUntilStopped(player);

            await Assert.That((playing.TotalMilliseconds, paused.TotalMilliseconds, sought.TotalMilliseconds)).IsEqualTo((expected, expected, 7));
        }

        /// <summary>The source has a click at frame 1000 of 2500, and a tone in the last 100.</summary>
        [Test]
        public async Task Mp3SoundIsWhereTheEncoderTookIt()
        {
            using var file = File.OpenRead(TestFixtures.Path("click.mp3"));
            var samples = SoundDecoder.DecodeMp3(file, CancellationToken.None);

            await Assert.That(samples.FrameCount).IsEqualTo(2500);
            await Assert.That(Array.FindIndex(samples.Values, IsLoud)).IsEqualTo(1000);
            await Assert.That(Array.FindLastIndex(samples.Values, IsLoud)).IsEqualTo(2499);

            static bool IsLoud(float sample) => MathF.Abs(sample) > 0.3f;
        }

        [Test]
        [Arguments(1)]
        [Arguments(7)]
        [Arguments(1000)]
        [Arguments(100_000)]
        public async Task BarsShowTheWholeSound(int frameCount)
        {
            const int BarCount = 300;

            // Loud only at the last frame, on the second channel
            var samples = new float[frameCount * 2];
            samples[^1] = -0.5f;
            samples[0] = 0.25f;
            var peaks = WaveformPeaks.Create(samples, channels: 2);

            await Assert.That(peaks.GetBar(BarCount - 1, BarCount).Lowest).IsEqualTo(-1);
            await Assert.That(peaks.GetBar(0, BarCount).Highest).IsEqualTo(0.5f);
        }
    }
}
