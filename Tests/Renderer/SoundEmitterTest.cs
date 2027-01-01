using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging.Abstractions;
using ValveKeyValue;
using ValveResourceFormat.IO;
using ValveResourceFormat.Renderer;
using ValveResourceFormat.Renderer.Audio;
using ValveResourceFormat.Renderer.Entities;

namespace Tests.Renderer
{
    public class SoundEmitterTest
    {
        private sealed class SilentDevice : IAudioDevice
        {
            public int SampleRate => 48000;
            public int Channels => 2;
            public void SubmitSamples(ReadOnlySpan<float> samples) => Thread.Sleep(5);
            public void Dispose() { }
        }

        private sealed class Emitter(EntitySystem system, Scene scene) : BaseEntity(system, scene, "emitter");

        [Test]
        public async Task FollowsEntityAndBlocksItsRepeats()
        {
            using var fileLoader = new GameFileLoader(null, null);
            using var context = new RendererContext(fileLoader, NullLogger.Instance);
            using var scene = new Scene(context);
            using var device = new SilentDevice();
            using var player = new SoundEventPlayer(context, device);

            // Waits out its first interval, so it is active without a sound file
            var data = KVObject.Collection();
            data.Add("type", "csgo_mega");
            data.Add("enable_retrigger", true);
            data.Add("retrigger_interval_min", 1000f);
            data.Add("retrigger_interval_max", 1000f);
            data.Add("block_duration", 1000f);
            player.Bank.AddSoundEvent("test", data);

            var system = new EntitySystem(context);
            var emitter = new Emitter(system, scene);
            var sound = context.Sound.Play("test", emitter);

            await Assert.That(context.Sound.Play("test", emitter).IsValid).IsFalse();
            await Assert.That(context.Sound.Play("test", new Emitter(system, scene)).IsValid).IsTrue();

            emitter.Teleport(new Vector3(1f, 2f, 3f), null);
            player.Update(new Camera());

            await Assert.That(sound.Position).IsEqualTo(new Vector3(1f, 2f, 3f));
        }
    }
}
