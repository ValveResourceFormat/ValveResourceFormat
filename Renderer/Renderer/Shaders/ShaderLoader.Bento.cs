using System.Globalization;
using System.IO;
using OpenTK.Graphics.OpenGL;

namespace ValveResourceFormat.Renderer.Shaders
{
    public partial class ShaderLoader
    {
        /// <summary>A field of a Bento feature block, which is one combo.</summary>
        /// <param name="Combo">The combo name, which is the field name.</param>
        /// <param name="Feature">The <c>Feature.Field</c> name.</param>
        /// <param name="IsBoolean">Whether the field is a <c>b32</c> rather than a domain.</param>
        /// <param name="Max">The highest value of the domain, higher combo values clamp to it.</param>
        /// <param name="Low">The lowest value of the domain.</param>
        internal readonly record struct BentoFeatureField(string Combo, string Feature, bool IsBoolean, int Max, int Low = 0);

        /// <summary>The vertex inputs and samplers a Bento program declares. The names come from the Bento source.</summary>
        internal sealed class BentoInterface
        {
            /// <summary>A vertex shader input.</summary>
            /// <param name="Name">The declared name.</param>
            /// <param name="Location">The attribute location.</param>
            /// <param name="Type">The GL type of one element.</param>
            /// <param name="Size">The element count, 1 for a non-array.</param>
            public readonly record struct VertexInput(string Name, int Location, ActiveAttribType Type, int Size);

            /// <summary>A texture sampler.</summary>
            /// <param name="Name">The declared name.</param>
            /// <param name="Binding">The binding, which is its texture unit.</param>
            /// <param name="Type">The GL type of one element.</param>
            /// <param name="Size">The element count, 1 for a non-array.</param>
            public readonly record struct Sampler(string Name, int Binding, ActiveUniformType Type, int Size);

            private static readonly ActiveAttribType[] FloatTypes = [ActiveAttribType.Float, ActiveAttribType.FloatVec2, ActiveAttribType.FloatVec3, ActiveAttribType.FloatVec4];
            private static readonly ActiveAttribType[] IntTypes = [ActiveAttribType.Int, ActiveAttribType.IntVec2, ActiveAttribType.IntVec3, ActiveAttribType.IntVec4];
            private static readonly ActiveAttribType[] UnsignedIntTypes = [ActiveAttribType.UnsignedInt, ActiveAttribType.UnsignedIntVec2, ActiveAttribType.UnsignedIntVec3, ActiveAttribType.UnsignedIntVec4];

            /// <summary>Gets the inputs of the vertex stage.</summary>
            public List<VertexInput> VertexInputs { get; } = [];

            /// <summary>Gets the samplers that any stage declares.</summary>
            public List<Sampler> Samplers { get; } = [];

            /// <summary>Adds the attributes and textures one stage declares.</summary>
            /// <param name="stage">The generated stage.</param>
            /// <param name="attributeNames">The vertex input names by location.</param>
            /// <param name="samplerNames">The sampler names by binding.</param>
            public void AddStage(ShokadoStage stage, IReadOnlyDictionary<int, string> attributeNames, IReadOnlyDictionary<int, string> samplerNames)
            {
                foreach (var attribute in stage.Attributes)
                {
                    var name = attributeNames[attribute.Location];

                    VertexInputs.Add(new VertexInput(name, attribute.Location, GetAttributeType(attribute), attribute.Size));
                }

                foreach (var texture in stage.Textures)
                {
                    var name = samplerNames[texture.Binding];

                    if (Samplers.Exists(sampler => sampler.Name == name))
                    {
                        continue;
                    }

                    Samplers.Add(new Sampler(name, texture.Binding, GetSamplerType(texture), texture.Size));
                }
            }

            private static ActiveAttribType GetAttributeType(ShokadoAttribute attribute)
            {
                var types = attribute.Scalar switch
                {
                    ShokadoScalar.Float => FloatTypes,
                    ShokadoScalar.Int => IntTypes,
                    ShokadoScalar.UnsignedInt => UnsignedIntTypes,
                    _ => throw new NotSupportedException($"A {attribute.Scalar} attribute has no GL attribute type."),
                };

                return types[attribute.Components - 1];
            }

            private static ActiveUniformType GetSamplerType(ShokadoTexture texture)
            {
                switch (texture.Dimensions)
                {
                    case 2 when texture.Multisampled:
                        return ActiveUniformType.Sampler2DMultisample;
                    case 2 when texture.Layered:
                        return ActiveUniformType.Sampler2DArray;
                    case 2:
                        return ActiveUniformType.Sampler2D;
                    case 3:
                        return ActiveUniformType.Sampler3D;
                    case 6 when texture.Layered:
                        return ActiveUniformType.SamplerCubeMapArray;
                    case 6:
                        return ActiveUniformType.SamplerCube;
                    default:
                        throw new NotSupportedException($"A {texture.Dimensions} dimension texture has no GL uniform type.");
                }
            }
        }

        /// <summary>Generates the SPIR-V of each Bento stage for the combos of one variant, and loads it into the stage objects.</summary>
        private static BentoInterface CompileBentoObjects(int[] shaderObjects, ShaderProgramType[] shaderStages, string shaderName, string shaderFileName, IReadOnlyDictionary<string, byte> arguments, ParsedShaderData parsedData)
        {
            var features = parsedData.BentoFeatures;
            var featureNames = new string[features.Length];
            var featureValues = new string[features.Length];

            for (var i = 0; i < features.Length; i++)
            {
                var field = features[i];

                if (!arguments.TryGetValue(field.Combo, out var value))
                {
                    value = parsedData.Defines[field.Combo];
                }

                featureNames[i] = field.Feature;

                if (field.IsBoolean)
                {
                    featureValues[i] = value != 0 ? "true" : "false";
                }
                else
                {
                    featureValues[i] = value.ToString(CultureInfo.InvariantCulture);
                }
            }

            var bentoInterface = new BentoInterface();
            var module = parsedData.AcquireBentoModule();

            try
            {
                for (var s = 0; s < shaderStages.Length; s++)
                {
                    var entry = parsedData.BentoEntries[shaderStages[s]];
                    var stage = module.Generate(entry, featureNames, featureValues);

                    var spirv = SpirvNames.Add(SpirvDepthImages.Patch(stage.Spirv), shaderStages[s]);

                    GL.ShaderBinary(1, [shaderObjects[s]], ShaderBinaryFormat.ShaderBinaryFormatSpirV, spirv, spirv.Length * sizeof(uint));
                    GL.SpecializeShader(shaderObjects[s], entry, 0, [], []);

                    bentoInterface.AddStage(stage, parsedData.BentoAttributes, parsedData.BentoSamplers);
                }
            }
            catch (ShaderCompilerException e)
            {
                var argsDescription = GetArgumentDescription(SortAndFilterArguments(parsedData.Defines, arguments));

                throw new ShaderCompilerException($"Failed to compile shader {shaderFileName}{argsDescription} (original={shaderName}):\n\n{e.Message}", e);
            }
            finally
            {
                parsedData.ReleaseBentoModule();
            }

            return bentoInterface;
        }

        // Combo values outside the field domain clamp to its bounds
        private static IReadOnlyDictionary<string, byte> ClampBentoArguments(ParsedShaderData parsedData, IReadOnlyDictionary<string, byte> arguments)
        {
            Dictionary<string, byte>? clamped = null;

            foreach (var field in parsedData.BentoFeatures)
            {
                if (!arguments.TryGetValue(field.Combo, out var value))
                {
                    continue;
                }

                var bounded = (byte)Math.Clamp(value, field.Low, field.Max);

                if (bounded == value)
                {
                    continue;
                }

                clamped ??= new Dictionary<string, byte>(arguments);
                clamped[field.Combo] = bounded;
            }

            return clamped ?? arguments;
        }

        // Module files as shader root relative paths
        private static void AddBentoSourceFiles(ShokadoModule module, ParsedShaderData parsedData)
        {
            var root = ShaderParser.ShaderSourceDirectory;

            if (root == null)
            {
                return;
            }

            foreach (var dependency in module.Dependencies)
            {
                var relativePath = Path.GetRelativePath(root, dependency);

                parsedData.SourceFiles.Add(relativePath.Replace(Path.DirectorySeparatorChar, '/'));
            }
        }

        // Directories an import searches, in order
        private static List<string> GetBentoIncludeDirectories(string path)
        {
            var directories = new List<string>();
            var fileDirectory = Path.GetDirectoryName(path);

            if (fileDirectory != null)
            {
                directories.Add(fileDirectory);
            }

            var sourceDirectory = ShaderParser.ShaderSourceDirectory;

            if (sourceDirectory != null)
            {
                directories.Add(sourceDirectory);
                directories.Add(Path.Combine(sourceDirectory, "common"));
            }

            return directories;
        }
    }
}
