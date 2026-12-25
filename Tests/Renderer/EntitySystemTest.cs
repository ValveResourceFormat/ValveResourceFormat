using System.Threading.Tasks;
using Microsoft.Extensions.Logging.Abstractions;
using ValveResourceFormat;
using ValveResourceFormat.IO;
using ValveResourceFormat.Renderer;
using ValveResourceFormat.Renderer.Entities;
using ValveResourceFormat.Renderer.World;
using ValveResourceFormat.ResourceTypes;

namespace Tests.Renderer
{
    public class EntitySystemTest
    {
        private sealed class ReceiverEntity(EntitySystem system, EntitySpawnInfo spawnInfo) : BaseEntity(system, spawnInfo)
        {
            public bool HasSpawned { get; private set; }
            public List<string> Inputs { get; } = [];

            public override void Spawn()
            {
                base.Spawn();
                HasSpawned = true;
            }

            public override bool AcceptInput(string inputName, EntityInputData data)
            {
                Inputs.Add(inputName);
                return true;
            }
        }

        private readonly List<IDisposable> disposables = [];

        [After(HookType.Test)]
        public void DisposeAll()
        {
            for (var i = disposables.Count - 1; i >= 0; i--)
            {
                disposables[i].Dispose();
            }

            disposables.Clear();
        }

        private (EntitySystem System, SpawnGroup SpawnGroup) CreateWorld()
        {
            var fileLoader = new GameFileLoader(null, null);
            disposables.Add(fileLoader);

            var context = new RendererContext(fileLoader, NullLogger.Instance);
            disposables.Add(context);

            var scene = new Scene(context);
            disposables.Add(scene);

            var system = new EntitySystem(context, scene) { Enabled = true };
            system.RegisterEntity("my_receiver", static (system, spawnInfo) => new ReceiverEntity(system, spawnInfo));

            var spawnGroup = new SpawnGroup("maps/test", scene, Matrix4x4.CreateTranslation(100f, 0f, 0f));
            system.SpawnGroupManager.LoadSpawnGroup(spawnGroup);
            system.SpawnGroupManager.SynchronouslySpawnGroup(spawnGroup);

            return (system, spawnGroup);
        }

        [Test]
        public async Task SpawnsRegisteredClass()
        {
            var (system, spawnGroup) = CreateWorld();

            var entity = system.SpawnEntity(new EntityLump.Entity
            {
                ["classname"] = "My_Receiver",
                ["targetname"] = "receiver",
                ["origin"] = "1 2 3",
            }, spawnGroup);

            await Assert.That(entity).IsTypeOf<ReceiverEntity>();
            await Assert.That(((ReceiverEntity)entity!).HasSpawned).IsTrue();
            await Assert.That(entity.WorldOrigin).IsEqualTo(new Vector3(1f, 2f, 3f));
            await Assert.That(entity.SpawnGroup).IsSameReferenceAs(spawnGroup);
            await Assert.That(system.FindByTargetName("receiver")).IsSameReferenceAs(entity);
        }

        private static ReceiverEntity SpawnReceiver(EntitySystem system, SpawnGroup spawnGroup)
            => (ReceiverEntity)system.SpawnEntity(new EntityLump.Entity
            {
                ["classname"] = "my_receiver",
                ["targetname"] = "receiver",
            }, spawnGroup)!;

        [Test]
        [Arguments(-1, 3)]
        [Arguments(0, 3)]
        [Arguments(1, 1)]
        public async Task CountsConnectionPerEntity(int timesToFire, int expected)
        {
            var (system, spawnGroup) = CreateWorld();
            var receiver = SpawnReceiver(system, spawnGroup);

            var data = new EntityLump.Entity { ["classname"] = "logic_relay" };
            data.AddConnection("OnTrigger", "receiver", "Open", timesToFire: timesToFire);

            BaseEntity[] relays = [system.SpawnEntity(data, spawnGroup)!, system.SpawnEntity(data, spawnGroup)!];

            foreach (var relay in relays)
            {
                for (var i = 0; i < 3; i++)
                {
                    system.TriggerOutput(relay, "OnTrigger");
                }
            }

            system.Update(EntitySystem.TickInterval * 2f);

            await Assert.That(receiver.Inputs.Count).IsEqualTo(expected * relays.Length);
        }

        [Test]
        public async Task EntityGoesWithItsSpawnGroup()
        {
            var (system, spawnGroup) = CreateWorld();
            var receiver = SpawnReceiver(system, spawnGroup);

            system.SpawnGroupManager.UnloadSpawnGroup(spawnGroup);

            await Assert.That(receiver.IsRemoved).IsTrue();
            await Assert.That(() => SpawnReceiver(system, spawnGroup)).Throws<InvalidOperationException>();
        }

        [Test]
        public async Task SpawnsInDefaultGroupWhileNoneIsActive()
        {
            var (system, spawnGroup) = CreateWorld();
            var data = new EntityLump.Entity { ["classname"] = "my_receiver" };

            var entity = system.SpawnEntity(data)!;

            await Assert.That(entity.SpawnGroup).IsNotNull();
            await Assert.That(entity.SpawnGroup).IsSameReferenceAs(system.ActiveSpawnGroup);

            system.SpawnGroupManager.PerformActivateSpawnGroup(spawnGroup);

            await Assert.That(system.SpawnEntity(data)!.SpawnGroup).IsSameReferenceAs(spawnGroup);
        }
    }
}
