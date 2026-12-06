using System.Globalization;
using System.Text;

namespace ValveResourceFormat.Renderer.Shaders
{
    /// <summary>
    /// Names the interface variables and resources of generated SPIR-V by location and binding. The driver
    /// otherwise names an unnamed variable by its SPIR-V id and matches the stages by that name, so ids that
    /// differ between the stages fail the link.
    /// </summary>
    internal static class SpirvNames
    {
        private const uint OpName = 5;
        private const uint OpTypeImage = 25;
        private const uint OpTypeStruct = 30;
        private const uint OpTypeArray = 28;
        private const uint OpTypeRuntimeArray = 29;
        private const uint OpTypePointer = 32;
        private const uint OpVariable = 59;
        private const uint OpDecorate = 71;
        private const uint OpGroupMemberDecorate = 75;

        private const uint DecorationBufferBlock = 3;
        private const uint DecorationLocation = 30;
        private const uint DecorationBinding = 33;

        private const uint ImageSampledStorage = 2;

        private const uint StorageClassUniformConstant = 0;
        private const uint StorageClassInput = 1;
        private const uint StorageClassUniform = 2;
        private const uint StorageClassOutput = 3;
        private const uint StorageClassStorageBuffer = 12;

        private const int HeaderWords = 5;

        /// <summary>Adds an <c>OpName</c> to each vertex output, fragment input, uniform block, storage block and sampled texture.</summary>
        /// <param name="spirv">The module words.</param>
        /// <param name="stage">The stage of the module, which picks the interface variables to name.</param>
        /// <returns>The module with the names.</returns>
        public static uint[] Add(uint[] spirv, ShaderProgramType stage)
        {
            var interfaceClass = stage switch
            {
                ShaderProgramType.Vertex => StorageClassOutput,
                ShaderProgramType.Fragment => StorageClassInput,
                _ => uint.MaxValue,
            };

            var locations = new Dictionary<uint, uint>();
            var bindings = new Dictionary<uint, uint>();
            var pointees = new Dictionary<uint, uint>();
            var elements = new Dictionary<uint, uint>();
            var structs = new HashSet<uint>();
            var storageImages = new HashSet<uint>();
            var bufferBlocks = new HashSet<uint>();
            var named = new HashSet<uint>();
            var variables = new List<(uint Id, uint Type, uint StorageClass)>();
            var firstAnnotation = spirv.Length;

            for (var i = HeaderWords; i < spirv.Length;)
            {
                var opcode = spirv[i] & 0xFFFF;
                var wordCount = (int)(spirv[i] >> 16);

                if (opcode >= OpDecorate && opcode <= OpGroupMemberDecorate && firstAnnotation == spirv.Length)
                {
                    firstAnnotation = i;
                }

                switch (opcode)
                {
                    case OpName:
                        named.Add(spirv[i + 1]);
                        break;
                    case OpTypeImage:
                        if (spirv[i + 7] == ImageSampledStorage)
                        {
                            storageImages.Add(spirv[i + 1]);
                        }

                        break;
                    case OpTypeStruct:
                        structs.Add(spirv[i + 1]);
                        break;
                    case OpTypeArray:
                    case OpTypeRuntimeArray:
                        elements[spirv[i + 1]] = spirv[i + 2];
                        break;
                    case OpTypePointer:
                        pointees[spirv[i + 1]] = spirv[i + 3];
                        break;
                    case OpVariable:
                        variables.Add((spirv[i + 2], spirv[i + 1], spirv[i + 3]));
                        break;
                    case OpDecorate:
                        ReadDecoration(spirv, i, locations, bindings, bufferBlocks);
                        break;
                }

                i += wordCount;
            }

            var names = new List<uint>();

            foreach (var (id, type, storageClass) in variables)
            {
                if (storageClass == interfaceClass)
                {
                    if (locations.TryGetValue(id, out var location))
                    {
                        AddName(names, named, id, string.Create(CultureInfo.InvariantCulture, $"varying{location}"));
                    }

                    continue;
                }

                if (!bindings.TryGetValue(id, out var binding))
                {
                    continue;
                }

                var pointee = pointees[type];

                while (elements.TryGetValue(pointee, out var element))
                {
                    pointee = element;
                }

                var isStruct = structs.Contains(pointee);
                var isStorage = storageClass == StorageClassStorageBuffer || bufferBlocks.Contains(pointee);
                var isBlock = isStruct && (storageClass == StorageClassUniform || storageClass == StorageClassStorageBuffer);
                var prefix = "texture";

                if (isBlock)
                {
                    prefix = isStorage ? "ssbo" : "ubo";
                }
                else if (storageClass != StorageClassUniformConstant || storageImages.Contains(pointee))
                {
                    continue;
                }

                // Stages declare different members of the same binding, so their resources must not share a name
                var name = string.Create(CultureInfo.InvariantCulture, $"{stage}_{prefix}{binding}");

                AddName(names, named, id, name);

                if (isBlock)
                {
                    AddName(names, named, pointee, name + "Block");
                }
            }

            var result = new uint[spirv.Length + names.Count];
            Array.Copy(spirv, 0, result, 0, firstAnnotation);
            names.CopyTo(result, firstAnnotation);
            Array.Copy(spirv, firstAnnotation, result, firstAnnotation + names.Count, spirv.Length - firstAnnotation);

            return result;
        }

        private static void ReadDecoration(uint[] spirv, int at, Dictionary<uint, uint> locations, Dictionary<uint, uint> bindings, HashSet<uint> bufferBlocks)
        {
            var target = spirv[at + 1];
            var decoration = spirv[at + 2];

            switch (decoration)
            {
                case DecorationLocation:
                    locations[target] = spirv[at + 3];
                    break;
                case DecorationBinding:
                    bindings[target] = spirv[at + 3];
                    break;
                case DecorationBufferBlock:
                    bufferBlocks.Add(target);
                    break;
            }
        }

        private static void AddName(List<uint> names, HashSet<uint> named, uint id, string name)
        {
            if (!named.Add(id))
            {
                return;
            }

            var text = Encoding.ASCII.GetBytes(name);
            var textWords = (text.Length / 4) + 1;
            var packed = new byte[textWords * 4];
            text.CopyTo(packed, 0);

            names.Add(((uint)(2 + textWords) << 16) | OpName);
            names.Add(id);

            for (var i = 0; i < textWords; i++)
            {
                names.Add(BitConverter.ToUInt32(packed, i * 4));
            }
        }
    }
}
