using System.Linq;
using System.Threading.Tasks;
using TUnit.Assertions.Enums;
using ValveResourceFormat;
using ValveResourceFormat.ResourceTypes;
using ValveResourceFormat.ResourceTypes.ModelData;

namespace Tests.Resources
{
    public class ModelDataTest
    {
        // Truck-like: one mesh per level, switch values per level.
        private static readonly long[] TruckMasks = [1, 2, 4];
        private static readonly float[] TruckSwitches = [0f, 35f, 50f];

        // A LODGroupAll mesh (mask 7) plus a second LOD0-only mesh.
        private static readonly long[] AllGroupMasks = [1, 2, 4, 1, 7];
        private static readonly float[] AllGroupSwitches = [0f, 35f, 50f];

        // Mesh 0 is in LOD0 only, mesh 1 is in LODs 1-7, with 8 switch values.
        private static readonly long[] AlchemistMasks = [0x01, 0xFE];
        private static readonly float[] AlchemistSwitches = [0f, 1f, 1f, 1f, 1f, 1f, 1f, 1f];

        // No mesh in LOD0.
        private static readonly long[] EmptyLod0Masks = [2, 4];

        private static readonly int[] TruckLevels = [0, 1, 2];
        private static readonly int[] AlchemistLevels = [0, 1, 2, 3, 4, 5, 6, 7];
        private static readonly int[] EmptyLod0Levels = [1, 2];

        // lod_test.vmdl_c fixture: 5 embedded meshes, one per LOD level.
        private static readonly int[] FixtureLevels = [0, 1, 2, 3, 4];
        private static readonly float[] FixtureSwitches = [0f, 5f, 10f, 15f, 20f];

        [Test]
        public async Task ContiguousLods()
        {
            var lod = new ModelLodInfo(TestFixtures.ModelLodData(TruckMasks, TruckSwitches));

            using (Assert.Multiple())
            {
                await Assert.That(lod.LowestLevel).IsEqualTo(0);
                await Assert.That(lod.AvailableLevels).IsEquivalentTo(TruckLevels, EqualityComparer<int>.Default, CollectionOrdering.Matching);
                await Assert.That(lod.LevelCount).IsEqualTo(3);

                await Assert.That(lod.IsMeshInLevel(0, 0)).IsTrue();
                await Assert.That(lod.IsMeshInLevel(1, 1)).IsTrue();
                await Assert.That(lod.IsMeshInLevel(2, 2)).IsTrue();
                await Assert.That(lod.IsMeshInLevel(0, 1)).IsFalse();
                await Assert.That(lod.IsMeshInLevel(1, 0)).IsFalse();

            }
        }

        [Test]
        public async Task SelectLevelFollowsMetric()
        {
            var lod = new ModelLodInfo(TestFixtures.ModelLodData(TruckMasks, TruckSwitches));

            using (Assert.Multiple())
            {
                // The metric grows as the model gets smaller on screen.
                await Assert.That(lod.SelectLevel(0f)).IsEqualTo(0);
                await Assert.That(lod.SelectLevel(34f)).IsEqualTo(0);
                await Assert.That(lod.SelectLevel(35f)).IsEqualTo(1);
                await Assert.That(lod.SelectLevel(49f)).IsEqualTo(1);
                await Assert.That(lod.SelectLevel(50f)).IsEqualTo(2);
                await Assert.That(lod.SelectLevel(1000f)).IsEqualTo(2);

            }
        }

        [Test]
        public async Task HasDistinctLevelsDetectsRealLods()
        {
            using (Assert.Multiple())
            {
                // No LOD data, or a single level: nothing to switch between.
                await Assert.That(new ModelLodInfo(TestFixtures.ModelLodData([], [])).HasDistinctLevels).IsFalse();
                await Assert.That(new ModelLodInfo(TestFixtures.ModelLodData([0x01], [])).HasDistinctLevels).IsFalse();

                // A mesh present in every level with no switch distances is always shown, not a LOD.
                await Assert.That(new ModelLodInfo(TestFixtures.ModelLodData([0xFF], [])).HasDistinctLevels).IsFalse();
                await Assert.That(new ModelLodInfo(TestFixtures.ModelLodData([0x03, 0x03], [])).HasDistinctLevels).IsFalse();

                // Distinct geometry per level: real LODs.
                await Assert.That(new ModelLodInfo(TestFixtures.ModelLodData(TruckMasks, TruckSwitches)).HasDistinctLevels).IsTrue();
                await Assert.That(new ModelLodInfo(TestFixtures.ModelLodData(AlchemistMasks, AlchemistSwitches)).HasDistinctLevels).IsTrue();

                // An empty level is a distinct state, so meshes only in LOD1 are a real LOD.
                await Assert.That(new ModelLodInfo(TestFixtures.ModelLodData([2, 2, 2, 2, 2], [0f, 2f])).HasDistinctLevels).IsTrue();
            }
        }

        [Test]
        public async Task MetricRangePerLevel()
        {
            var lod = new ModelLodInfo(TestFixtures.ModelLodData(TruckMasks, TruckSwitches));
            var noSwitches = new ModelLodInfo(TestFixtures.ModelLodData(TruckMasks, []));
            var emptyMiddle = new ModelLodInfo(TestFixtures.ModelLodData([1, 4], [0f, 5f, 10f]));

            using (Assert.Multiple())
            {
                // Each level runs from its own switch value up to the next level's, the top one open-ended.
                await Assert.That(lod.GetMetricRange(0)).IsEqualTo((0f, 35f));
                await Assert.That(lod.GetMetricRange(1)).IsEqualTo((35f, 50f));
                await Assert.That(lod.GetMetricRange(2)).IsEqualTo((50f, null));

                // No switch data: everything collapses to an open range from 0.
                await Assert.That(noSwitches.GetMetricRange(0)).IsEqualTo((0f, null));

                // A level without meshes belongs to the range before it.
                await Assert.That(emptyMiddle.GetMetricRange(0)).IsEqualTo((0f, 10f));

            }
        }

        [Test]
        public async Task MultipleLevelsPerMesh()
        {
            var lod = new ModelLodInfo(TestFixtures.ModelLodData(AlchemistMasks, AlchemistSwitches));

            using (Assert.Multiple())
            {
                await Assert.That(lod.CombinedMask).IsEqualTo(0xFF);
                await Assert.That(lod.LowestLevel).IsEqualTo(0);
                await Assert.That(lod.AvailableLevels).IsEquivalentTo(AlchemistLevels, EqualityComparer<int>.Default, CollectionOrdering.Matching);
                await Assert.That(lod.LevelCount).IsEqualTo(8);

                await Assert.That(lod.IsMeshInLevel(0, 0)).IsTrue();
                await Assert.That(lod.IsMeshInLevel(0, 1)).IsFalse();
                await Assert.That(lod.IsMeshInLevel(1, 0)).IsFalse();
                await Assert.That(lod.IsMeshInLevel(1, 1)).IsTrue();
                await Assert.That(lod.IsMeshInLevel(1, 7)).IsTrue();

            }
        }

        [Test]
        public async Task MeshInAllLevelsIsLodGroupAll()
        {
            var lod = new ModelLodInfo(TestFixtures.ModelLodData(AllGroupMasks, AllGroupSwitches));

            using (Assert.Multiple())
            {
                // Only the mask-7 mesh spans every level.
                await Assert.That(lod.IsMeshInAllLevels(4)).IsTrue();
                await Assert.That(lod.IsMeshInAllLevels(0)).IsFalse();
                await Assert.That(lod.IsMeshInAllLevels(1)).IsFalse();
                await Assert.That(lod.IsMeshInAllLevels(2)).IsFalse();
                await Assert.That(lod.IsMeshInAllLevels(3)).IsFalse();

                // A single populated level is not treated as "all levels".
                await Assert.That(new ModelLodInfo(TestFixtures.ModelLodData([1, 1], [0f])).IsMeshInAllLevels(0)).IsFalse();

            }
        }

        [Test]
        public async Task EmptyLod0FallsBackToLowestPopulated()
        {
            var lod = new ModelLodInfo(TestFixtures.ModelLodData(EmptyLod0Masks, []));

            using (Assert.Multiple())
            {
                await Assert.That(lod.LowestLevel).IsEqualTo(1);
                await Assert.That(lod.AvailableLevels).IsEquivalentTo(EmptyLod0Levels, EqualityComparer<int>.Default, CollectionOrdering.Matching);
                await Assert.That(lod.LevelCount).IsEqualTo(3);
                // With no switch values, automatic selection stays at the lowest populated level.
                await Assert.That(lod.SelectLevel(1000f)).IsEqualTo(1);

            }
        }

        [Test]
        public async Task NoLodData()
        {
            var lod = new ModelLodInfo(TestFixtures.ModelLodData([], []));

            using (Assert.Multiple())
            {
                await Assert.That(lod.CombinedMask).IsEqualTo(0);
                await Assert.That(lod.LowestLevel).IsEqualTo(0);
                await Assert.That(lod.AvailableLevels).IsEmpty();
                await Assert.That(lod.LevelCount).IsEqualTo(0);
                // A mesh with no mask entry is treated as always present.
                await Assert.That(lod.IsMeshInLevel(0, 0)).IsTrue();

            }
        }

        // lod_test is a synthetic 5-LOD model with embedded meshes and one mesh per level.
        [Test]
        public async Task FixtureLodInfoMatchesData()
        {
            using var resource = new Resource();
            resource.Read(TestFixtures.Path("lod_test.vmdl_c"));

            var lod = ((Model)resource.DataBlock!).LodInfo;

            using (Assert.Multiple())
            {
                await Assert.That(lod.LowestLevel).IsEqualTo(0);
                await Assert.That(lod.AvailableLevels).IsEquivalentTo(FixtureLevels, EqualityComparer<int>.Default, CollectionOrdering.Matching);
                await Assert.That(lod.LevelCount).IsEqualTo(5);
                await Assert.That(lod.SwitchDistances).IsEquivalentTo(FixtureSwitches, EqualityComparer<float>.Default, CollectionOrdering.Matching);

            }
        }

        /// <summary>
        /// Mesh group names encode body groups: <c>group_@choice</c> declares one choice, with newer
        /// models burying the authored name behind a marker. A name without the separator declares none.
        /// </summary>
        [Test]
        public async Task MeshGroupNamesDecodeIntoBodyGroups()
        {
            using var resource = TestFixtures.Load("necro_archer.vmdl_c");
            var groups = ((Model)resource.DataBlock!).MeshGroups;

            var lone = groups.BodyGroups[0];
            var gear = groups.BodyGroups[1];

            using (Assert.Multiple())
            {
                await Assert.That(groups.Names).IsEquivalentTo([
                    "default_#&necro_archer_model",
                    "necro_gear1_@0_#&necro_archer_gear1",
                    "necro_gear1_@1_#&necro_archer_gear2",
                    "necro_gear1_@2_#&necro_archer_gear3",
                ], StringComparer.Ordinal, CollectionOrdering.Matching);

                // A group holding one choice is compiled without the choice index.
                await Assert.That(groups.BodyGroups).Count().IsEqualTo(2);
                await Assert.That(lone.Name).IsEqualTo("default");
                await Assert.That(lone.Choices.Select(choice => choice.Name))
                    .IsEquivalentTo(["necro_archer_model"], StringComparer.Ordinal, CollectionOrdering.Matching);
                await Assert.That(lone.Choices[0].Indexed).IsFalse();

                await Assert.That(gear.Name).IsEqualTo("necro_gear1");
                await Assert.That(gear.Choices.Select(choice => choice.Indexed))
                    .IsEquivalentTo([true, true, true], EqualityComparer<bool>.Default, CollectionOrdering.Matching);
                await Assert.That(gear.Choices.Select(choice => choice.Name))
                    .IsEquivalentTo(["necro_archer_gear1", "necro_archer_gear2", "necro_archer_gear3"], StringComparer.Ordinal, CollectionOrdering.Matching);

                // A choice's index is the bit it occupies in a mesh's group mask.
                await Assert.That(gear.Choices.Select(choice => choice.GroupIndex))
                    .IsEquivalentTo([1, 2, 3], EqualityComparer<int>.Default, CollectionOrdering.Matching);
                await Assert.That(gear.Choices.Select(choice => groups.Names[choice.GroupIndex]))
                    .IsEquivalentTo(gear.Choices.Select(choice => choice.FullName), StringComparer.Ordinal, CollectionOrdering.Matching);

                // The default mask picks the base model plus the first gear choice.
                await Assert.That(groups.Defaults)
                    .IsEquivalentTo(["default_#&necro_archer_model", "necro_gear1_@0_#&necro_archer_gear1"], StringComparer.Ordinal, CollectionOrdering.Matching);

                // A model that declares no groups draws everything.
                using var noGroups = TestFixtures.Load("box_creature_ik_model.vmdl_c");
                var empty = ((Model)noGroups.DataBlock!).MeshGroups;

                await Assert.That(empty.Names).IsEmpty();
                await Assert.That(empty.IsMeshInAnyGroup(0, ["anything"])).IsTrue();
                await Assert.That(empty.IndexOf("anything")).IsEqualTo(-1);
            }
        }

        /// <summary>
        /// Every mesh owns a contiguous slice of one bone remap table, the last running to its end.
        /// </summary>
        [Test]
        public async Task BoneRemapSlicesTileTheTable()
        {
            using var resource = TestFixtures.Load("necro_archer.vmdl_c");
            var model = (Model)resource.DataBlock!;
            var remap = model.BoneRemapTable;

            var boneCount = model.Skeleton.Bones.Length;

            using (Assert.Multiple())
            {
                await Assert.That(remap.MeshCount).IsEqualTo(4);
                await Assert.That(remap.Table.Length).IsEqualTo(244);
                await Assert.That(remap.GetMeshStart(0)).IsZero();

                var expectedStart = 0;
                for (var meshIndex = 0; meshIndex < remap.MeshCount; meshIndex++)
                {
                    await Assert.That(remap.GetMeshStart(meshIndex)).IsEqualTo(expectedStart);
                    await Assert.That(remap.GetMeshTable(meshIndex)!.Length).IsEqualTo(remap.GetMeshBoneCount(meshIndex));
                    expectedStart += remap.GetMeshBoneCount(meshIndex);
                }

                await Assert.That(expectedStart).IsEqualTo(remap.Table.Length);

                // Every entry addresses a real skeleton bone.
                await Assert.That(remap.Table.ToArray()).All(index => index >= 0 && index < boneCount);

                await Assert.That(model.GetRemapTable(1)).IsEquivalentTo(remap.GetMeshTable(1)!, EqualityComparer<int>.Default, CollectionOrdering.Matching);
                await Assert.That(model.GetRemapTable(remap.MeshCount)).IsNull();
            }
        }

        /// <summary>
        /// A mesh's own index addresses the model's LOD mask table, which covers embedded and referenced
        /// meshes alike, so an embedded mesh is not necessarily the nth entry of it.
        /// </summary>
        [Test]
        public async Task MeshesCarryTheMaskTheirOwnIndexAddresses()
        {
            using var resource = TestFixtures.Load("lod_test.vmdl_c");
            var model = (Model)resource.DataBlock!;

            var meshes = model.GetEmbeddedMeshes().ToList();
            var lod = model.LodInfo;

            using (Assert.Multiple())
            {
                await Assert.That(meshes).Count().IsEqualTo(5);

                foreach (var mesh in meshes)
                {
                    await Assert.That(mesh.LodMask).IsEqualTo(lod.GetMeshMask(mesh.MeshIndex));
                    await Assert.That(mesh.Mesh).IsNotNull();
                    await Assert.That(mesh.Name).IsNotEmpty();
                }

                await Assert.That(meshes.Select(mesh => mesh.LodMask).Order())
                    .IsEquivalentTo([1L, 2L, 4L, 8L, 16L], EqualityComparer<long>.Default, CollectionOrdering.Matching);

                for (var level = 0; level < 5; level++)
                {
                    var atLevel = model.GetEmbeddedMeshesForLod(level).Select(mesh => mesh.MeshIndex).ToList();
                    var expected = meshes.Where(mesh => lod.IsMeshInLevel(mesh.MeshIndex, level)).Select(mesh => mesh.MeshIndex).ToList();

                    await Assert.That(atLevel).IsEquivalentTo(expected, EqualityComparer<int>.Default, CollectionOrdering.Matching);
                }
            }
        }

        /// <summary>
        /// A model whose meshes live in their own vmesh files reports them as references, keyed by the
        /// same mesh index as an embedded mesh.
        /// </summary>
        [Test]
        public async Task ReferencedMeshesUseTheSameIndexSpaceAsEmbeddedOnes()
        {
            using var resource = TestFixtures.Load("alchemist.vmdl_c");
            var model = (Model)resource.DataBlock!;

            var references = model.GetReferenceMeshNamesAndLoD().ToList();
            var embedded = model.GetEmbeddedMeshes().ToList();

            using (Assert.Multiple())
            {
                await Assert.That(references).IsNotEmpty();

                foreach (var reference in references)
                {
                    await Assert.That(reference.MeshName).EndsWith(".vmesh");
                    await Assert.That(reference.LodMask).IsEqualTo(model.LodInfo.GetMeshMask(reference.MeshIndex));
                }

                // A slot is filled by one or the other, never both.
                await Assert.That(references.Select(reference => reference.MeshIndex)
                    .Intersect(embedded.Select(mesh => mesh.MeshIndex))).IsEmpty();
            }
        }

        /// <summary>
        /// A model without an embedded mesh block takes its hitbox sets and attachments from the first
        /// external mesh that has them.
        /// </summary>
        [Test]
        public async Task ExternalMeshesSupplyHitboxesAndAttachments()
        {
            using var resource = TestFixtures.Load("alchemist.vmdl_c");
            var model = (Model)resource.DataBlock!;

            // Has hitboxes but no attachments.
            using var firstResource = TestFixtures.Load("chen_weapon.vmesh_c");
            var first = (Mesh)firstResource.DataBlock!;

            // Has both.
            using var secondResource = TestFixtures.Load("ghostanim_bg_ghostanim_lod0.vmesh_c");
            var second = (Mesh)secondResource.DataBlock!;

            using (Assert.Multiple())
            {
                await Assert.That(model.HitboxSets).IsEmpty();
                await Assert.That(model.Attachments).IsEmpty();

                model.SetExternalMeshData(first, 0);

                await Assert.That(model.HitboxSets).IsSameReferenceAs(first.HitboxSets);
                await Assert.That(model.HitboxSets).IsNotEmpty();
                await Assert.That(model.Attachments).IsEmpty();

                model.SetExternalMeshData(second, 1);

                await Assert.That(model.HitboxSets).IsSameReferenceAs(first.HitboxSets);
                await Assert.That(model.Attachments).IsSameReferenceAs(second.Attachments);
                await Assert.That(model.Attachments).IsNotEmpty();
            }
        }
    }
}
