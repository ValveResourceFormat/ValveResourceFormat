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

            return (new EntitySystem(context), new SpawnGroup("maps/test", scene, Matrix4x4.CreateTranslation(100f, 0f, 0f)));
        }

        [Test]
        public async Task SpawnsRegisteredClass()
        {
            var (system, spawnGroup) = CreateWorld();
            system.RegisterEntity("my_receiver", static (system, spawnInfo) => new ReceiverEntity(system, spawnInfo));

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

        [Test]
        public async Task RegisteredClassReplacesBuiltIn()
        {
            var (system, spawnGroup) = CreateWorld();
            var data = new EntityLump.Entity { ["classname"] = "logic_relay" };

            await Assert.That(system.SpawnEntity(data, spawnGroup)).IsTypeOf<LogicRelay>();

            system.RegisterEntity("logic_relay", static (system, spawnInfo) => new ReceiverEntity(system, spawnInfo));

            await Assert.That(system.SpawnEntity(data, spawnGroup)).IsTypeOf<ReceiverEntity>();
        }

        [Test]
        public async Task SpawnsNothingWithoutClassname()
        {
            var (system, spawnGroup) = CreateWorld();

            await Assert.That(system.SpawnEntity(new EntityLump.Entity(), spawnGroup)).IsNull();
        }

        [Test]
        public async Task ConnectionBuiltInCodeFiresInput()
        {
            var (system, spawnGroup) = CreateWorld();
            system.RegisterEntity("my_receiver", static (system, spawnInfo) => new ReceiverEntity(system, spawnInfo));

            var relayData = new EntityLump.Entity { ["classname"] = "logic_relay" };
            relayData.AddConnection(new EntityLump.Connection
            {
                SourceEntity = relayData,
                OutputName = "OnTrigger",
                InputName = "Open",
                TargetName = "receiver",
                TargetType = EntityIOTargetType.EntityName,
                OverrideParam = string.Empty,
                Delay = 0f,
                TimesToFire = -1,
            });

            var relay = system.SpawnEntity(relayData, spawnGroup)!;
            var receiver = (ReceiverEntity)system.SpawnEntity(new EntityLump.Entity
            {
                ["classname"] = "my_receiver",
                ["targetname"] = "receiver",
            }, spawnGroup)!;

            system.Enabled = true;
            system.TriggerOutput(relay, "OnTrigger");
            system.Update(EntitySystem.TickInterval * 2f);

            await Assert.That(receiver.Inputs).Contains("Open");
        }

        [Test]
        public async Task EntityBuiltInCodeHasNoInputConnections()
        {
            var entity = new EntityLump.Entity { ["targetname"] = "receiver" };

            await Assert.That(entity.ParentLump).IsNull();
            await Assert.That(entity.GetInputConnections(null)).IsEmpty();
        }
    }
}
