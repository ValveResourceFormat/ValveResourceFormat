using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Extensions.Logging;
using OpenTK.Graphics.OpenGL;

namespace ValveResourceFormat.Renderer
{
    /// <summary>
    /// Binds and deletes vertex array objects. Canonical locations let any shader draw any VAO, so debug
    /// builds check for mismatches.
    /// </summary>
    public static class VertexArray
    {
        /// <summary>Attribute location bitmasks of a VAO, and the attribute names when the geometry declares them.</summary>
        private record struct Supplies(int Locations, int AsInteger, string[]? Names);

        /// <summary>The R32_UINT attributes of a VAO, and the locations currently set up as four normalized bytes.</summary>
        private sealed class PackedAttributes
        {
            public readonly List<(int Location, int Offset)> Attributes = [];
            public int AsBytes;
        }

        /// <summary>A VAO handle with the device that owns it, since devices number their objects independently.</summary>
        private readonly record struct VaoKey(GraphicsDevice? Device, int Vao);

        private static readonly Dictionary<VaoKey, Supplies> SuppliesByVao = [];
        private static readonly Dictionary<VaoKey, PackedAttributes> PackedByVao = [];
        private static readonly HashSet<(int Program, int Missing, int WrongKind)> Reported = [];

        // Every GL context has its own render loop thread, and they all create geometry through here
        private static readonly Lock StateLock = new();

        // Draws are batched by material, so this pair rarely changes. Without it every draw costs two hash lookups.
        private static VaoKey lastVao;
        private static int lastProgram = -1;
        private static VaoKey lastPreparedVao;
        private static int lastPreparedProgram = -1;

        private static VaoKey GetKey(int vao) => new(GraphicsDevice.Current, vao);

        /// <summary>Forgets a deleted VAO, whose handle OpenGL hands out again.</summary>
        [Conditional("DEBUG")]
        private static void Forget(int vao)
        {
            lock (StateLock)
            {
                SuppliesByVao.Remove(GetKey(vao));
                lastVao = default;
            }
        }

        /// <summary>Starts recording a newly created VAO. The handle may have belonged to a deleted one.
        /// Handbuilt geometry also passes the names it declares, which locate its custom attributes.</summary>
        [Conditional("DEBUG")]
        internal static void StartRecording(int vao, string[]? names = null)
        {
            lock (StateLock)
            {
                SuppliesByVao[GetKey(vao)] = new Supplies(0, 0, names);
                lastVao = default;
            }
        }

        [Conditional("DEBUG")]
        private static void Record(int vao, int location, bool integer)
        {
            lock (StateLock)
            {
                ref var supplies = ref CollectionsMarshal.GetValueRefOrAddDefault(SuppliesByVao, GetKey(vao), out _);

                supplies.Locations |= 1 << location;

                if (integer)
                {
                    supplies.AsInteger |= 1 << location;
                }
            }
        }

        /// <summary>Reports a shader and VAO that disagree about attributes. Once per shader and problem,
        /// since every mesh drawn with that shader repeats it.</summary>
        [Conditional("DEBUG")]
        public static void Validate(int vao, Shader shader)
        {
            Supplies supplies;
            var key = GetKey(vao);

            lock (StateLock)
            {
                if (key == lastVao && shader.Program == lastProgram)
                {
                    return;
                }

                lastVao = key;
                lastProgram = shader.Program;

                if (!SuppliesByVao.TryGetValue(key, out supplies))
                {
                    return;
                }
            }

            if (!shader.EnsureLoaded())
            {
                return;
            }

            var missing = shader.RequiredAttributes & ~supplies.Locations;

            // Undefined per spec, and Nvidia patches the shader for it: "recompiled based on GL state"
            var wrongKind = (shader.IntegerAttributes ^ supplies.AsInteger) & shader.RequiredAttributes & supplies.Locations;

            // Prepare sets a packed attribute up as the kind the shader declares
            wrongKind &= ~GetPackedLocations(vao);

            if ((missing | wrongKind) == 0)
            {
                return;
            }

            lock (StateLock)
            {
                if (!Reported.Add((shader.Program, missing, wrongKind)))
                {
                    return;
                }
            }

            var geometry = DescribeVertexArray(vao);

            if (missing != 0)
            {
                shader.Logger.LogDebug("{Attributes} ({ShaderName}) missing from mesh {Geometry}",
                    shader.DescribeAttributes(missing), shader.Name, geometry);

                // An unknown name shifts the slots of the custom attributes sorted after it,
                // so their locations are wrong too
                foreach (var name in shader.DescribeAttributes(missing).Split(", "))
                {
                    if (supplies.Names != null && !supplies.Names.Contains(name))
                    {
                        shader.Logger.LogDebug("{Geometry} declares {Names}, so every custom attribute after {Attribute} sits at a different location than {ShaderName} expects",
                            geometry, string.Join(", ", supplies.Names), name, shader.Name);
                    }
                }
            }

            if (wrongKind != 0)
            {
                shader.Logger.LogDebug("Shader {ShaderName} declares {Attributes} as {Declared}, but {Geometry} supplies {Supplied} data",
                    shader.Name, shader.DescribeAttributes(wrongKind), (shader.IntegerAttributes & wrongKind) != 0 ? "integer" : "float",
                    geometry, (supplies.AsInteger & wrongKind) != 0 ? "integer" : "float");
            }
        }

        /// <summary>Names a VAO by the debug label of its geometry.</summary>
        private static string DescribeVertexArray(int vao)
        {
            GL.GetObjectLabel(ObjectLabelIdentifier.VertexArray, vao, 256, out _, out var label);

            return string.IsNullOrEmpty(label) ? $"vertex array {vao}" : label;
        }

        private static int GetPackedLocations(int vao)
        {
            lock (StateLock)
            {
                if (!PackedByVao.TryGetValue(GetKey(vao), out var packed))
                {
                    return 0;
                }

                var locations = 0;

                foreach (var (location, _) in packed.Attributes)
                {
                    locations |= 1 << location;
                }

                return locations;
            }
        }

        /// <summary>Sets up the R32_UINT attributes of a VAO as the kind a shader declares, then validates the pair.
        /// A float attribute reads the four bytes as normalized unsigned bytes.</summary>
        // TODO: replace this with two [[requires]]-guarded attribute fields (f32x4 and u32) once shokado supports requires on struct fields
        public static void Prepare(int vao, Shader shader)
        {
            PackedAttributes? packed;
            var key = GetKey(vao);

            lock (StateLock)
            {
                if (key == lastPreparedVao && shader.Program == lastPreparedProgram)
                {
                    packed = null;
                }
                else
                {
                    lastPreparedVao = key;
                    lastPreparedProgram = shader.Program;
                    PackedByVao.TryGetValue(key, out packed);
                }
            }

            if (packed != null && shader.EnsureLoaded())
            {
                foreach (var (location, offset) in packed.Attributes)
                {
                    var bit = 1 << location;

                    if ((shader.RequiredAttributes & bit) == 0)
                    {
                        continue;
                    }

                    var asBytes = (shader.IntegerAttributes & bit) == 0;

                    if (asBytes == ((packed.AsBytes & bit) != 0))
                    {
                        continue;
                    }

                    if (asBytes)
                    {
                        GL.VertexArrayAttribFormat(vao, location, 4, VertexAttribType.UnsignedByte, true, offset);
                        packed.AsBytes |= bit;
                    }
                    else
                    {
                        GL.VertexArrayAttribIFormat(vao, location, 1, VertexAttribType.UnsignedInt, offset);
                        packed.AsBytes &= ~bit;
                    }
                }
            }

            Validate(vao, shader);
        }

        /// <summary>Binds a VAO to draw with a shader.</summary>
        public static void Bind(int vao, Shader shader)
        {
            Prepare(vao, shader);
            GL.BindVertexArray(vao);
        }

        /// <summary>Sets one attribute's format, for both the handbuilt and the game mesh paths.</summary>
        public static void SetAttribFormat(int vao, int location, DXGI_FORMAT format, int offset)
        {
            var (count, type, normalized, integer) = format switch
            {
                DXGI_FORMAT.R32_FLOAT => (1, VertexAttribType.Float, false, false),
                DXGI_FORMAT.R32G32_FLOAT => (2, VertexAttribType.Float, false, false),
                DXGI_FORMAT.R32G32B32_FLOAT => (3, VertexAttribType.Float, false, false),
                DXGI_FORMAT.R32G32B32A32_FLOAT => (4, VertexAttribType.Float, false, false),
                DXGI_FORMAT.R16G16_FLOAT => (2, VertexAttribType.HalfFloat, false, false),
                DXGI_FORMAT.R16G16B16A16_FLOAT => (4, VertexAttribType.HalfFloat, false, false),

                DXGI_FORMAT.R8G8B8A8_UNORM => (4, VertexAttribType.UnsignedByte, true, false),
                DXGI_FORMAT.R16G16_UNORM => (2, VertexAttribType.UnsignedShort, true, false),
                DXGI_FORMAT.R16G16B16A16_UNORM => (4, VertexAttribType.UnsignedShort, true, false),
                DXGI_FORMAT.R16G16_SNORM => (2, VertexAttribType.Short, true, false),

                DXGI_FORMAT.R32_UINT => (1, VertexAttribType.UnsignedInt, false, true),
                DXGI_FORMAT.R8G8B8A8_UINT => (4, VertexAttribType.UnsignedByte, false, true),
                DXGI_FORMAT.R16G16B16A16_UINT => (4, VertexAttribType.UnsignedShort, false, true),
                DXGI_FORMAT.R16G16_SINT => (2, VertexAttribType.Short, false, true),
                DXGI_FORMAT.R16G16B16A16_SINT => (4, VertexAttribType.Short, false, true),
                DXGI_FORMAT.R32G32B32A32_SINT => (4, VertexAttribType.Int, false, true),

                // :VertexAttributeFormat - When adding new attribute here, also implement it in the VBIB code
                _ => throw new NotImplementedException($"Unknown vertex attribute format {format} (location {location})"),
            };

            Record(vao, location, integer);

            if (format == DXGI_FORMAT.R32_UINT)
            {
                AddPacked(vao, location, offset);
            }

            if (integer)
            {
                GL.VertexArrayAttribIFormat(vao, location, count, type, offset);
            }
            else
            {
                GL.VertexArrayAttribFormat(vao, location, count, type, normalized, offset);
            }
        }

        private static void AddPacked(int vao, int location, int offset)
        {
            lock (StateLock)
            {
                var key = GetKey(vao);

                if (!PackedByVao.TryGetValue(key, out var packed))
                {
                    packed = new PackedAttributes();
                    PackedByVao.Add(key, packed);
                }

                packed.Attributes.Add((location, offset));
                lastPreparedVao = default;
            }
        }

        /// <summary>Deletes a VAO.</summary>
        public static void Delete(int vao)
        {
            GL.DeleteVertexArray(vao);

            lock (StateLock)
            {
                PackedByVao.Remove(GetKey(vao));
                lastPreparedVao = default;
            }

            Forget(vao);
        }
    }
}
