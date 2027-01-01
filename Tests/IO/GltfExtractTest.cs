using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using SharpGLTF.Schema2;
using TUnit.Assertions.Enums;
using ValvePak;
using ValveResourceFormat;
using ValveResourceFormat.CompiledShader;
using ValveResourceFormat.IO;
using ValveResourceFormat.NavMesh;
using ValveResourceFormat.ResourceTypes;
using ValveResourceFormat.Serialization.KeyValues;

namespace Tests.IO
{
    public class GltfExtractTest
    {
        [Test]
        public async Task TestSkinnedAnimatedExport()
        {
            using var resource = new Resource();
            var modelPath = TestFixtures.Path("box_creature_ik_model.vmdl_c");
            resource.Read(modelPath);

            var dir = Path.Combine(Path.GetTempPath(), "vrf_skinned_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            var outPath = Path.Combine(dir, "box_creature.glb");

            try
            {
                var gltf = new GltfModelExporter(new NullFileLoader())
                {
                    ExportMaterials = false,
                    ProgressReporter = new Progress<string>(progress => { }),
                };
                gltf.Export(resource, outPath);

                var root = ModelRoot.Load(outPath);

                // root_motion has no per-frame bone animation, so its translation displacement is purely baked
                // root motion (~47.92 source units forward, ~1.22 m after the source-to-glTF unit conversion).
                var anim = root.LogicalAnimations.Single(a => a.Name == "box_creature_leggy_walk");
                var rootMotionNode = root.LogicalNodes.Single(n => n.Name == "root_motion");
                var sampler = anim.FindTranslationChannel(rootMotionNode)?.GetTranslationSampler();
                await Assert.That(sampler).IsNotNull().Because("root_motion bone should have a translation channel");
                Debug.Assert(sampler is not null);

                var keys = sampler.GetLinearKeys().ToArray();
                var displacement = keys[^1].Value - keys[0].Value;
                await Assert.That(displacement.Length()).IsGreaterThan(1f).Because("root motion should travel the skeleton forward");

                // Each joint's world transform times its inverse-bind matrix is unit-scaled: the conversion is
                // baked into the geometry, so the armature is identity.
                var skin = root.LogicalSkins[0];
                for (var i = 0; i < skin.JointsCount; i++)
                {
                    var (joint, inverseBind) = skin.GetJoint(i);
                    var bind = joint.WorldMatrix * inverseBind;

                    using (Assert.Multiple())
                    {
                        await Assert.That(bind.X.AsVector3().Length()).IsEqualTo(1f).Within(0.01f).Because($"joint {joint.Name}");
                        await Assert.That(bind.Y.AsVector3().Length()).IsEqualTo(1f).Within(0.01f).Because($"joint {joint.Name}");
                        await Assert.That(bind.Z.AsVector3().Length()).IsEqualTo(1f).Within(0.01f).Because($"joint {joint.Name}");
                    }
                }
            }
            finally
            {
                Directory.Delete(dir, true);
            }
        }

        // Regression guard for issue #1135: the source->glTF conversion is baked into geometry and bone
        // transforms instead of living on a node, so the armature carries no scale. If a 0.0254 scale leaked
        // back onto the skeleton or mesh nodes, applying transforms in Blender would blow the skinned mesh up.
        [Test]
        public async Task TestSkinnedArmatureHasUnitScale()
        {
            await WithExportedGlb("box_creature_ik_model.vmdl_c", async root =>
            {
                var skin = root.LogicalSkins[0];

                using (Assert.Multiple())
                {
                    for (var i = 0; i < skin.JointsCount; i++)
                    {
                        var (joint, _) = skin.GetJoint(i);
                        await Assert.That(WorldScale(joint)).IsLessThan(0.02f).Because($"joint {joint.Name} should be unit-scaled");
                    }

                    foreach (var node in root.LogicalNodes.Where(n => n.Mesh != null))
                    {
                        await Assert.That(WorldScale(node)).IsLessThan(0.02f).Because($"mesh node {node.Name} should be unit-scaled");
                    }
                }
            });
        }

        // Regression guard for issue #1135: translation keys must be in meters, matching the armature.
        // Inch keys under a 0.0254 armature scale stretch bones ~39x once transforms are applied.
        [Test]
        public async Task TestSkinnedAnimationStaysMeterScaled()
        {
            await WithExportedGlb("box_creature_ik_model.vmdl_c", async root =>
            {
                var anim = root.LogicalAnimations.Single(a => a.Name == "box_creature_leggy_walk");

                var maxTranslation = 0f;
                foreach (var channel in anim.Channels)
                {
                    var sampler = channel.GetTranslationSampler();
                    if (sampler == null)
                    {
                        continue;
                    }

                    foreach (var key in sampler.GetLinearKeys())
                    {
                        maxTranslation = MathF.Max(maxTranslation, MathF.Abs(key.Value.X));
                        maxTranslation = MathF.Max(maxTranslation, MathF.Abs(key.Value.Y));
                        maxTranslation = MathF.Max(maxTranslation, MathF.Abs(key.Value.Z));
                    }
                }

                using (Assert.Multiple())
                {
                    await Assert.That(maxTranslation).IsGreaterThan(0.5f).Because("expected meter-scale motion (baked root motion ~1.2 m)");
                    await Assert.That(maxTranslation).IsLessThan(3f).Because("translations must be in meters, not source inches (~39x larger)");
                }
            });
        }

        // The non-skinned mesh path bakes the conversion into vertex positions, leaving the node at identity.
        // Geometry must be in meters with no residual node scale or placement.
        [Test]
        public async Task TestStaticMeshConversionBakedIntoGeometry()
        {
            await WithExportedGlb("chen_weapon.vmesh_c", async root =>
            {
                var meshNodes = root.LogicalNodes.Where(n => n.Mesh != null).ToList();
                await Assert.That(meshNodes).IsNotEmpty();

                var min = new Vector3(float.MaxValue);
                var max = new Vector3(float.MinValue);

                using (Assert.Multiple())
                {
                    foreach (var node in meshNodes)
                    {
                        await Assert.That(node.WorldMatrix.IsIdentity).IsTrue().Because($"node {node.Name} should be identity; the conversion is baked into the geometry");

                        foreach (var primitive in node.Mesh.Primitives)
                        {
                            foreach (var position in primitive.GetVertexAccessor("POSITION").AsVector3Array())
                            {
                                min = Vector3.Min(min, position);
                                max = Vector3.Max(max, position);
                            }
                        }
                    }

                    var extent = (max - min).Length();
                    await Assert.That(extent).IsGreaterThan(1f).Because("expected real geometry");
                    await Assert.That(extent).IsLessThan(20f).Because("geometry must be in meters, not source inches (~39x larger)");
                }
            });
        }

        [Test]
        public async Task TestStandaloneMeshExportIncludesSkeleton()
        {
            await WithExportedGlb("ghostanim_bg_ghostanim_lod0.vmesh_c", async root =>
            {
                await Assert.That(root.LogicalSkins).IsNotEmpty()
                    .Because("a standalone .vmesh_c with a render skeleton should still export rigged");

                var skin = root.LogicalSkins[0];
                await Assert.That(skin.JointsCount).IsEqualTo(5);

                var baseJoint = skin.Joints.SingleOrDefault(n => n.Name == "Base");
                await Assert.That(baseJoint).IsNotNull();

                var childJoint = skin.Joints.Single(n => n.Name == "Attachment_2");
                await Assert.That(childJoint.VisualParent?.Name).IsEqualTo("Base")
                    .Because("Attachment_2 names \"Base\" as its m_parentName");
            });
        }

        [Test]
        public async Task TestStandaloneMeshWithRepeatedBoneNameExportsRigged()
        {
            // Has a second "root" bone parented to the first one, which every other bone names as its parent
            await WithExportedGlb("dcg_tower_dire_base_destruction.vmesh_c", async root =>
            {
                await Assert.That(root.LogicalSkins).IsNotEmpty();

                var roots = root.LogicalSkins[0].Joints.Where(n => n.Name == "root").ToArray();

                using (Assert.Multiple())
                {
                    await Assert.That(roots).Count().IsEqualTo(2);
                    await Assert.That(roots[1].VisualParent).IsEqualTo(roots[0]);
                }
            });
        }

        [Test]
        public async Task TestStandaloneMeshWithBoneHashesOnlyExportsUnrigged()
        {
            // Older render skeletons store bone hashes and bind poses, but no named bones to build joints from
            await WithExportedGlb("blackin_bg_body_lod0.vmesh_c", async root =>
            {
                using (Assert.Multiple())
                {
                    await Assert.That(root.LogicalSkins).IsEmpty();
                    await Assert.That(root.LogicalNodes.Where(n => n.Mesh != null)).IsNotEmpty();
                }
            });
        }

        private static float WorldScale(Node node)
        {
            Matrix4x4.Decompose(node.WorldMatrix, out var scale, out _, out _);
            return (scale - Vector3.One).Length();
        }

        private static async Task WithExportedGlb(string fileName, Func<ModelRoot, Task> assert, IFileLoader? fileLoader = null, bool exportExtras = false)
        {
            using var resource = new Resource();
            resource.Read(TestFixtures.Path(fileName));

            var dir = Path.Combine(Path.GetTempPath(), "vrf_gltf_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);

            try
            {
                var outPath = Path.Combine(dir, "export.glb");
                new GltfModelExporter(fileLoader ?? new NullFileLoader())
                {
                    ExportMaterials = false,
                    ExportExtras = exportExtras,
                    ProgressReporter = new Progress<string>(_ => { }),
                }.Export(resource, outPath);

                await assert(ModelRoot.Load(outPath));
            }
            finally
            {
                Directory.Delete(dir, true);
            }
        }

        [Test]
        public async Task TestExportSucceedsWithoutClothAnchor()
        {
            using var resource = new Resource();
            resource.Read(TestFixtures.Path("box_creature_ik_model.vmdl_c"));

            // This fixture has no procedural cloth, so the cloth-follow path is a no-op and export is unaffected.
            var model = (Model)resource.DataBlock!;
            await Assert.That(model.Skeleton.ClothSimulationRoot).IsNull();

            var gltf = new GltfModelExporter(new NullFileLoader())
            {
                ExportMaterials = false,
                ProgressReporter = new Progress<string>(progress => { }),
            };
            await Assert.That(() => gltf.Export(resource, null)).ThrowsNothing();
        }

        [Test]
        public void TestWorld()
        {
            using var resource = new Resource();
            var worldPath = TestFixtures.Path("world.vwrld_c");
            resource.Read(worldPath);

            var gltf = new GltfModelExporter(new NullFileLoader())
            {
                ExportMaterials = false,
                ProgressReporter = new Progress<string>(progress => { }),
            };
            gltf.Export(resource, null);
        }

        [Test]
        [Arguments("crate.v2.glb")]
        [Arguments("crate.v2.gltf")]
        public async Task FileNameWithADotIsKept(string fileName)
        {
            using var resource = new Resource();
            resource.Read(TestFixtures.Path("box_creature_model.vmdl_c"));
            var folder = Directory.CreateTempSubdirectory("vrf_gltf_");

            try
            {
                var exporter = new GltfModelExporter(new NullFileLoader()) { ExportMaterials = false };
                exporter.Export(resource, Path.Combine(folder.FullName, fileName));

                List<string> expected = [fileName, fileName.Replace("v2", "v2_physics", StringComparison.Ordinal)];

                if (fileName.EndsWith(".gltf", StringComparison.Ordinal))
                {
                    expected.Add("crate.v2.bin");
                    expected.Add("crate.v2_physics.bin");
                }

                var written = folder.EnumerateFiles().Select(file => file.Name);
                await Assert.That(written).IsEquivalentTo(expected, StringComparer.Ordinal, CollectionOrdering.Any);

                // Fails when the two models share a buffer
                await Assert.That(() => ModelRoot.Load(Path.Combine(folder.FullName, fileName))).ThrowsNothing();
            }
            finally
            {
                folder.Delete(recursive: true);
            }
        }

        [Test]
        public async Task FileNameWithAnEscapedSeparatorStaysInTheFolder()
        {
            using var resource = new Resource();
            resource.Read(TestFixtures.Path("box_creature_model.vmdl_c"));
            var folder = Directory.CreateTempSubdirectory("vrf_gltf_");

            try
            {
                var output = folder.CreateSubdirectory("output");
                var exporter = new GltfModelExporter(new NullFileLoader()) { ExportMaterials = false };
                exporter.Export(resource, Path.Combine(output.FullName, "..%2Fcrate.gltf"));

                var written = output.EnumerateFiles().Select(file => file.Name);
                await Assert.That(written).Contains("..%2Fcrate.gltf").And.Contains("..%2Fcrate.bin");
                await Assert.That(folder.EnumerateFiles()).IsEmpty();
            }
            finally
            {
                folder.Delete(recursive: true);
            }
        }

        [Test]
        public async Task TestNmSkeleton()
        {
            using var resource = new Resource();
            resource.Read(TestFixtures.Path("chicken.vnmskel_c"));

            ValveKeyValue.KVObject kv = ((BinaryKV3)resource.DataBlock!).Data;
            var boneIds = kv.GetArray<string>("m_boneIDs")!;

            await WithExportedGlb("chicken.vnmskel_c", async root =>
            {
                var skin = root.LogicalSkins.Single();
                await Assert.That(skin.JointsCount).IsEqualTo(boneIds.Length);

                // Joints are ordered by compiled bone index
                var jointNames = Enumerable.Range(0, skin.JointsCount).Select(i => skin.GetJoint(i).Joint.Name);
                await Assert.That(jointNames).IsEquivalentTo(boneIds, StringComparer.Ordinal, CollectionOrdering.Matching);
            });
        }

        [Test]
        public void TestNavMesh()
        {
            var navPath = TestFixtures.Path("workshop_example_tilemesh.nav");
            var navMeshFile = new NavMeshFile();
            navMeshFile.Read(navPath);

            var gltf = new GltfModelExporter(new NullFileLoader())
            {
                ExportMaterials = false,
                ProgressReporter = new Progress<string>(progress => { }),
            };
            gltf.Export(navMeshFile, navPath, (string?)null);
        }

        [Test]
        public async Task TestPhysicsCollisionMesh()
        {
            await WithExportedGlb("juggernaut.vphys_c", async root =>
            {
                var physicsNodes = root.LogicalNodes.Where(node => node.Mesh != null).ToArray();

                await Assert.That(physicsNodes).IsNotEmpty();
                await Assert.That(physicsNodes.All(node => node.Extras?["CollisionGroup"]?.GetValue<string>() == "default")).IsTrue();
            });
        }

        [Test]
        public async Task TestPhysicsZeroLengthCapsuleHasUnitNormals()
        {
            // Has a capsule whose two ends are the same point
            await WithExportedGlb("void_spirit_ar.vphys_c", async root =>
            {
                var normals = root.LogicalMeshes
                    .SelectMany(mesh => mesh.Primitives)
                    .SelectMany(primitive => primitive.GetVertexAccessor("NORMAL").AsVector3Array())
                    .ToArray();

                await Assert.That(normals).IsNotEmpty();
                await Assert.That(normals.All(normal => MathF.Abs(normal.Length() - 1f) < 1e-4f)).IsTrue();
            });
        }

        [Test]
        public async Task TestEntityVectorKeyValuesBecomeJsonArrays()
        {
            var vpkPath = TestFixtures.Path("entity_io_param_map_test.vpk");

            using var package = new Package();
            package.Read(vpkPath);
            using var loader = new GameFileLoader(package, vpkPath);
            using var resource = loader.LoadFileCompiled("maps/wtf/entities/default_ents.vents");

            var entity = ((EntityLump)resource!.DataBlock!).GetEntities()
                .First(entity => entity.TryGetValue("origin", out var value) && value.ValueType == ValveKeyValue.KVValueType.Array);

            var origin = GltfModelExporter.KeyValueToJson(entity["origin"]) as JsonArray;
            var expected = entity.GetVector3Property("origin");

            await Assert.That(origin).IsNotNull();

            var components = origin!.Select(component => component!.GetValue<float>());
            await Assert.That(components).IsEquivalentTo([expected.X, expected.Y, expected.Z], EqualityComparer<float>.Default, CollectionOrdering.Matching);
        }

        [Test]
        public async Task TestEntityExtrasAreWrittenPerEntityNode()
        {
            using var fileLoader = new FixtureModelFileLoader("wooden_crate_01.vmdl_c");

            await WithExportedGlb("default_ents_kv3_v4_zstd.vents_c", async root =>
            {
                var entityNodes = root.LogicalNodes.Where(node => node.Extras?["classname"] != null).ToArray();
                var uniqueIds = entityNodes.Select(node => node.Extras!["hammerUniqueId"]!.ToJsonString()).Distinct();

                using (Assert.Multiple())
                {
                    await Assert.That(root.LogicalMeshes.All(mesh => mesh.Extras?["classname"] == null)).IsTrue();
                    await Assert.That(entityNodes.Length).IsGreaterThan(root.LogicalMeshes.Count)
                        .Because("entities sharing a model share its meshes");
                    await Assert.That(uniqueIds.Count()).IsEqualTo(entityNodes.Length)
                        .Because("each entity keeps its own properties");
                }
            }, fileLoader, exportExtras: true);
        }

        [Test]
        public async Task TestMorphTargetNamesAreWrittenToMeshExtras()
        {
            var vpkPath = TestFixtures.Path("rubick_head_morph.vpk");

            using var package = new Package();
            package.Read(vpkPath);

            using var loader = new GameFileLoader(package, vpkPath);
            using var resource = loader.LoadFileCompiled("models/heroes/rubick/rubick_head_model.vmorf");
            var morph = (Morph)resource!.DataBlock!;
            morph.LoadFlexData(loader);

            // Only descriptors with flex data become morph targets, so only those are named.
            var flexData = morph.GetFlexVertexData();
            flexData.Remove("rubick_head_blink_L");

            var root = ModelRoot.CreateModel();
            var mesh = root.CreateMesh("rubick_head");
            mesh.Extras = new JsonObject();

            var morphTargetNames = GltfModelExporter.GetMorphTargetNames(morph, flexData);
            GltfModelExporter.AddMorphTargetNames(morphTargetNames, mesh);

            var targetNames = mesh.Extras["targetNames"]!.AsArray().Select(name => name!.GetValue<string>());

            using (Assert.Multiple())
            {
                await Assert.That(targetNames).IsEquivalentTo(["rubick_head_blink_R"], StringComparer.Ordinal, CollectionOrdering.Matching);
                await Assert.That(mesh.MorphWeights).IsEquivalentTo([0f], EqualityComparer<float>.Default, CollectionOrdering.Matching);
            }
        }

        /// <summary>
        /// Serves one fixture model for every model an entity lump asks for.
        /// </summary>
        private sealed class FixtureModelFileLoader : IFileLoader, IDisposable
        {
            private readonly Resource Model = new();

            public FixtureModelFileLoader(string modelFixture)
            {
                Model.Read(TestFixtures.Path(modelFixture));
            }

            public Resource? LoadFile(string file) => null;

            public Resource? LoadFileCompiled(string file) => file.EndsWith(".vmdl", StringComparison.OrdinalIgnoreCase) ? Model : null;

            public ShaderCollection? LoadShader(string shaderName) => null;

            public Stream? GetFileStream(string file) => null;

            public void Dispose() => Model.Dispose();
        }

        [Test]
        public async Task TestPhysicsDegenerateTriangleHasUnitNormal()
        {
            var normal = GltfModelExporter.ComputeNormal(Vector3.Zero, Vector3.Zero, Vector3.UnitX);

            await Assert.That(MathF.Abs(normal.Length() - 1f) < 1e-4f).IsTrue();
        }
    }
}
