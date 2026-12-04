namespace ValveResourceFormat.Renderer.Shaders
{
    /// <summary>
    /// Types the textures that are read with a depth comparison as depth images. The generator emits every image
    /// with Depth 0, and NVIDIA takes a slow path in each draw that binds a comparison-enabled depth texture to
    /// such a sampler.
    /// </summary>
    internal static class SpirvDepthImages
    {
        private const uint OpTypeImage = 25;
        private const uint OpTypeSampledImage = 27;
        private const uint OpTypePointer = 32;
        private const uint OpVariable = 59;
        private const uint OpLoad = 61;
        private const uint OpImageSampleImplicitLod = 87;
        private const uint OpImageSampleExplicitLod = 88;
        private const uint OpImageSampleDrefImplicitLod = 89;
        private const uint OpImageSampleDrefExplicitLod = 90;
        private const uint OpImageSampleProjImplicitLod = 91;
        private const uint OpImageSampleProjExplicitLod = 92;
        private const uint OpImageSampleProjDrefImplicitLod = 93;
        private const uint OpImageSampleProjDrefExplicitLod = 94;
        private const uint OpImageFetch = 95;
        private const uint OpImageGather = 96;
        private const uint OpImageDrefGather = 97;
        private const uint OpImage = 100;

        private const uint StorageClassUniformConstant = 0;

        private const int HeaderWords = 5;
        private const int BoundWord = 3;
        private const int ImageDepthWord = 4;

        /// <summary>The image, sampled image and pointer types of a depth variant.</summary>
        private readonly record struct DepthTypes(uint Image, uint SampledImage, uint Pointer);

        /// <summary>Retypes the combined image samplers that are only sampled with a depth comparison.</summary>
        /// <param name="spirv">The module words.</param>
        /// <returns>The module with the depth images, or <paramref name="spirv"/> when no sampler needs one.</returns>
        public static uint[] Patch(uint[] spirv)
        {
            var imageOfSampled = new Dictionary<uint, uint>();
            var sampledOfPointer = new Dictionary<uint, uint>();
            var imageAt = new Dictionary<uint, int>();
            var variableOfValue = new Dictionary<uint, uint>();
            var compared = new HashSet<uint>();
            var plain = new HashSet<uint>();

            for (var i = HeaderWords; i < spirv.Length;)
            {
                var opcode = spirv[i] & 0xFFFF;
                var wordCount = (int)(spirv[i] >> 16);

                switch (opcode)
                {
                    case OpTypeImage:
                        imageAt[spirv[i + 1]] = i;
                        break;
                    case OpTypeSampledImage:
                        imageOfSampled[spirv[i + 1]] = spirv[i + 2];
                        break;
                    case OpTypePointer when spirv[i + 2] == StorageClassUniformConstant && imageOfSampled.ContainsKey(spirv[i + 3]):
                        sampledOfPointer[spirv[i + 1]] = spirv[i + 3];
                        break;
                    case OpVariable when sampledOfPointer.ContainsKey(spirv[i + 1]):
                        variableOfValue[spirv[i + 2]] = spirv[i + 2];
                        break;
                    case OpLoad or OpImage when variableOfValue.TryGetValue(spirv[i + 3], out var variable):
                        variableOfValue[spirv[i + 2]] = variable;
                        break;
                    case OpImageSampleDrefImplicitLod or OpImageSampleDrefExplicitLod
                        or OpImageSampleProjDrefImplicitLod or OpImageSampleProjDrefExplicitLod or OpImageDrefGather:
                        if (variableOfValue.TryGetValue(spirv[i + 3], out var comparedVariable))
                        {
                            compared.Add(comparedVariable);
                        }

                        break;
                    case OpImageSampleImplicitLod or OpImageSampleExplicitLod
                        or OpImageSampleProjImplicitLod or OpImageSampleProjExplicitLod
                        or OpImageFetch or OpImageGather:
                        if (variableOfValue.TryGetValue(spirv[i + 3], out var plainVariable))
                        {
                            plain.Add(plainVariable);
                        }

                        break;
                }

                i += wordCount;
            }

            compared.ExceptWith(plain);

            if (compared.Count == 0)
            {
                return spirv;
            }

            var result = new List<uint>(spirv.Length + 16);
            var bound = spirv[BoundWord];
            var depthTypes = new Dictionary<uint, DepthTypes>();
            var variableTypes = new Dictionary<uint, DepthTypes>();
            result.AddRange(spirv.AsSpan(0, HeaderWords));

            for (var i = HeaderWords; i < spirv.Length;)
            {
                var opcode = spirv[i] & 0xFFFF;
                var wordCount = (int)(spirv[i] >> 16);
                var words = spirv.AsSpan(i, wordCount);
                var start = result.Count;

                switch (opcode)
                {
                    case OpVariable when compared.Contains(words[2]):
                        var sampled = sampledOfPointer[words[1]];

                        if (!depthTypes.TryGetValue(sampled, out var types))
                        {
                            types = new DepthTypes(bound++, bound++, bound++);
                            depthTypes.Add(sampled, types);
                            AddDepthTypes(result, spirv, imageAt[imageOfSampled[sampled]], types);
                        }

                        variableTypes[words[2]] = types;
                        start = result.Count;
                        result.AddRange(words);
                        result[start + 1] = types.Pointer;
                        break;
                    case OpLoad or OpImage when variableOfValue.TryGetValue(words[2], out var variable) && compared.Contains(variable):
                        var variableDepthTypes = variableTypes[variable];

                        result.AddRange(words);
                        result[start + 1] = opcode == OpLoad ? variableDepthTypes.SampledImage : variableDepthTypes.Image;
                        break;
                    default:
                        result.AddRange(words);
                        break;
                }

                i += wordCount;
            }

            var patched = result.ToArray();
            patched[BoundWord] = bound;

            return patched;
        }

        private static void AddDepthTypes(List<uint> result, uint[] spirv, int imageAt, DepthTypes types)
        {
            var imageWords = (int)(spirv[imageAt] >> 16);
            var imageStart = result.Count;

            result.AddRange(spirv.AsSpan(imageAt, imageWords));
            result[imageStart + 1] = types.Image;
            result[imageStart + ImageDepthWord] = 1;

            result.Add((3u << 16) | OpTypeSampledImage);
            result.Add(types.SampledImage);
            result.Add(types.Image);

            result.Add((4u << 16) | OpTypePointer);
            result.Add(types.Pointer);
            result.Add(StorageClassUniformConstant);
            result.Add(types.SampledImage);
        }
    }
}
