using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging.Abstractions;
using ValvePak;
using ValveResourceFormat;
using ValveResourceFormat.Blocks;
using ValveResourceFormat.IO;
using ValveResourceFormat.Renderer;
using ValveResourceFormat.Renderer.Audio;
using ValveResourceFormat.Renderer.Entities;
using ValveResourceFormat.Renderer.World;

namespace Tests.Renderer
{
    public class CancelLoadingTest
    {
        private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

        /// <summary>Finds no file, and stops at the first look for a file with the given end of the name.</summary>
        private sealed class SlowFileLoader(string slowFile) : GameFileLoader(null, null)
        {
            public ManualResetEventSlim IsReading { get; } = new();
            public ManualResetEventSlim CanGoOn { get; } = new();

            public override (string? PathOnDisk, Package? Package, PackageEntry? PackageEntry) FindFile(string file, bool logNotFound = true)
            {
                if (file.EndsWith(slowFile, StringComparison.Ordinal))
                {
                    IsReading.Set();
                    CanGoOn.Wait(Timeout);
                }

                return default;
            }
        }

        private sealed class SilentDevice : IAudioDevice
        {
            public int SampleRate => 44100;
            public int Channels => 2;
            public void SubmitSamples(ReadOnlySpan<float> samples) => Thread.Sleep(1);
            public void Dispose()
            {
            }
        }

        /// <summary>The files of a closed viewer may close only after the last read of each thread.</summary>
        [Test]
        [Arguments("map.nav")]
        [Arguments("soundevents_manifest.vrman_c")]
        [Arguments("test.vsnd_c")]
        public async Task WaitsForTheReadUnderWay(string slowFile)
        {
            using var fileLoader = new SlowFileLoader(slowFile);
            using var context = new RendererContext(fileLoader, NullLogger.Instance);
            using var scene = new Scene(context);
            using var device = new SilentDevice();
            using var player = new SoundEventPlayer(context, device);
            using var worldFile = new Resource { FileName = "maps/map/world.vwrld_c" };

            _ = player.LoadAsync();
            player.SoundCache.GetSound("test.vsnd");

            var world = new ValveResourceFormat.ResourceTypes.World { Resource = worldFile };
            var references = new ResourceExtRefList { Resource = worldFile };
            var loader = new WorldLoader(world, scene, new EntitySystem(context));
            var load = Task.Run(() => loader.Load(references));

            var hasBegun = fileLoader.IsReading.Wait(Timeout);
            context.CancelLoading();

            // Fails after the cancel, or before because the world is empty
            await load.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);

            var hasStoppedEarly = context.WaitForLoadingToStop(TimeSpan.FromMilliseconds(100));
            fileLoader.CanGoOn.Set();
            var hasStopped = context.WaitForLoadingToStop(Timeout);

            await Assert.That(hasBegun).IsTrue();
            await Assert.That(hasStoppedEarly).IsFalse();
            await Assert.That(hasStopped).IsTrue();
        }
    }
}
