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
    [NotInParallel(nameof(Sound))]
    public sealed class SoundEmitterTest : IDisposable
    {
        private sealed class SilentDevice : IAudioDevice
        {
            public int SampleRate => 48000;
            public int Channels => 2;

            public void SubmitSamples(ReadOnlySpan<float> samples) => Thread.Sleep(5);

            public void Dispose()
            {
            }
        }

        private sealed class Emitter(EntitySystem system, Scene scene) : BaseEntity(system, scene, "emitter");

        private readonly GameFileLoader fileLoader = new(null, null);
        private readonly RendererContext context;
        private readonly Scene scene;
        private readonly EntitySystem entitySystem;
        private readonly SilentDevice device = new();
        private readonly SoundEventPlayer player;

        public SoundEmitterTest()
        {
            context = new RendererContext(fileLoader, NullLogger.Instance);
            scene = new Scene(context);
            entitySystem = new EntitySystem(context);
            player = new SoundEventPlayer(fileLoader, device);
        }

        public void Dispose()
        {
            player.Dispose();
            device.Dispose();
            scene.Dispose();
            context.Dispose();
            fileLoader.Dispose();
        }

        // Waits out its first interval, so it is active without a sound file
        private void AddSound(params string[] flags)
        {
            var data = KVObject.Collection();
            data.Add("type", "csgo_mega");
            data.Add("enable_retrigger", true);
            data.Add("retrigger_interval_min", 1000f);
            data.Add("retrigger_interval_max", 1000f);
            data.Add("block_duration", 1000f);

            foreach (var flag in flags)
            {
                data.Add(flag, true);
            }

            player.Bank.AddSoundEvent("test", data);
        }

        [Test]
        public async Task FollowsEntityUntilPlaced()
        {
            AddSound();
            var emitter = new Emitter(entitySystem, scene);
            var sound = Sound.Play("test", emitter);

            emitter.Teleport(new Vector3(1f, 2f, 3f), null);
            player.Update(new Camera());
            await Assert.That(sound.Position).IsEqualTo(new Vector3(1f, 2f, 3f));

            sound.Position = Vector3.One;
            player.Update(new Camera());
            await Assert.That(sound.Position).IsEqualTo(Vector3.One);
        }

        [Test]
        public async Task StaysWithWorldPosition()
        {
            AddSound("use_world_position");
            var emitter = new Emitter(entitySystem, scene);
            var sound = Sound.Play("test", emitter);

            emitter.Teleport(new Vector3(1f, 2f, 3f), null);
            player.Update(new Camera());
            await Assert.That(sound.Position).IsEqualTo(Vector3.Zero);
        }

        [Test]
        public async Task BlocksRepeatsNearbyByDefault()
        {
            AddSound();

            await Assert.That(Sound.Play("test", Vector3.Zero).IsValid).IsTrue();
            await Assert.That(Sound.Play("test", new Vector3(5f, 0f, 0f)).IsValid).IsFalse();
            await Assert.That(Sound.Play("test", new Vector3(100f, 0f, 0f)).IsValid).IsTrue();
        }

        [Test]
        public async Task BlocksRepeatsPerEntity()
        {
            AddSound("block_matching_events", "block_match_entity");
            var first = new Emitter(entitySystem, scene);
            var second = new Emitter(entitySystem, scene);

            await Assert.That(Sound.Play("test", first).IsValid).IsTrue();
            await Assert.That(Sound.Play("test", first).IsValid).IsFalse();
            await Assert.That(Sound.Play("test", second).IsValid).IsTrue();
        }
    }
}
