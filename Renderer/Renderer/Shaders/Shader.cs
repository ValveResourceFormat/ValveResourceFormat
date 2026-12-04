using System.Diagnostics;
using System.IO.Hashing;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Extensions.Logging;
using OpenTK.Graphics.OpenGL;

namespace ValveResourceFormat.Renderer.Shaders
{
    /// <summary>OpenGL shader program with uniform management and material defaults.</summary>
    public class Shader
    {
        /// <summary>Gets the shader name (typically a Source 2 <c>.vfx</c> shader name).</summary>
        public string Name { get; }

        /// <summary>Gets a hash of <see cref="Name"/>, used to tell shaders apart in debug render modes.</summary>
        public uint NameHash { get; }

        /// <summary>Gets or sets the OpenGL program object handle.</summary>
        public int Program { get; set; }

        /// <summary>Gets a value indicating whether the shader link status has been checked.</summary>
        public bool IsLoaded { get; private set; }

        /// <summary>Gets a value indicating whether the shader linked successfully and is ready for use.</summary>
        public bool IsValid { get; private set; }

        /// <summary>Gets the compiled OpenGL shader stage object handles.</summary>
        public required int[] ShaderObjects { get; init; }

        /// <summary>Gets or sets the vertex inputs and samplers of a program compiled from Bento, which has no GL names to query.</summary>
        internal ShaderLoader.BentoInterface? BentoInterface { get; set; }

        /// <summary>Gets the static combo parameter values used to compile this shader variant.</summary>
        public required IReadOnlyDictionary<string, byte> Parameters { get; init; }

        /// <summary>Gets every static combo the source declares, unlike <see cref="Parameters"/>. Shared by every variant.</summary>
        public required IReadOnlyDictionary<string, byte> Defines { get; init; }

        /// <summary>Gets the set of render mode names supported by this shader.</summary>
        public required HashSet<string> RenderModes { get; init; }

        /// <summary>Gets the set of uniform names declared in the shader source.</summary>
        public required HashSet<string> UniformNames
        {
            get;
            init
            {
                field = value;
                Uniforms.EnsureCapacity(value.Count);

                foreach (var uniformName in value)
                {
                    Uniforms[uniformName] = (ActiveUniformType.FloatVec4, -1, false);
                }
            }
        }

        /// <summary>Gets the set of uniform names that require sRGB-to-linear conversion when setting material values.</summary>
        public required HashSet<string> SrgbUniforms { get; init; }

        /// <summary>Gets the set of sampler uniform names that use material address modes via <c>// Sampler(UserConfig)</c>.</summary>
        public required HashSet<string> SamplerUserConfigUniforms { get; init; }

        /// <summary>Gets the compiled expressions of the uniforms the <c>/* Expressions</c> blocks assign, used where game shader files do not provide them.</summary>
        public Dictionary<string, byte[]> Expressions { get; internal set; } = [];

        /// <summary>Gets the sampler uniform that holds the color of a material, annotated with <c>// RepresentativeTexture</c>, or <see langword="null"/> when the shader has none.</summary>
        public string? RepresentativeTexture { get; init; }

        private GlobalsLayout globalsLayout = GlobalsLayout.Empty;
        private GlobalsLayout expressionInputs = GlobalsLayout.Empty;

        /// <summary>Gets the packed layout of this shader's loose global uniforms, derived from the source and shared by every variant.</summary>
        public GlobalsLayout GlobalsLayout
        {
            get => globalsLayout;
            internal set
            {
                globalsLayout = value;

                Default.FloatParams.Clear();
                Default.IntParams.Clear();
                Default.VectorParams.Clear();
                Default.Matrices.Clear();

                AddDefaults(value);
                AddDefaults(expressionInputs);
            }
        }

        /// <summary>Gets the inputs only expressions read, which hold defaults but are never bound.</summary>
        public GlobalsLayout ExpressionInputs
        {
            get => expressionInputs;
            internal set
            {
                expressionInputs = value;
                AddDefaults(value);
            }
        }

        private void AddDefaults(GlobalsLayout layout)
        {
            foreach (var (name, defaultValue) in layout.FloatDefaults)
            {
                Default.FloatParams[name] = defaultValue;
            }

            foreach (var (name, defaultValue) in layout.IntDefaults)
            {
                Default.IntParams[name] = defaultValue;
            }

            foreach (var (name, defaultValue) in layout.VectorDefaults)
            {
                Default.VectorParams[name] = defaultValue;
            }

            foreach (var (name, defaultValue) in layout.MatrixDefaults)
            {
                Default.Matrices[name] = defaultValue;
            }
        }

        /// <summary>Gets the reserved texture uniforms this shader samples, seeded from the source and trimmed by <see cref="EnsureLoaded"/>.</summary>
        public HashSet<string> ReservedTexturesUsed { get; init; } = [];

        /// <summary>Gets whether the program samples <c>g_tSceneColor</c>.</summary>
        public bool ReadsSceneColor => ReservedTexturesUsed.Contains("g_tSceneColor");

        private readonly Dictionary<string, (ActiveUniformType Type, int Location, bool SrgbRead)> Uniforms = [];

        // First texture unit after the reserved slots
        private const int TextureUnitStart = (int)ReservedTextureSlots.Last + 1;

        // Texture unit of each active sampler by name without the array suffix, fixed at link time
        private readonly Dictionary<string, int> textureUnits = [];

#if DEBUG
        private static int maxCombinedTextureImageUnits;
#endif

        /// <summary>Gets the default <see cref="RenderMaterial"/> whose values serve as fallbacks when a material omits a uniform.</summary>
        public RenderMaterial Default { get; init; }

        /// <summary>Gets the <see cref="MaterialLoader"/> used to resolve fallback textures.</summary>
        internal MaterialLoader MaterialLoader { get; init; }

        /// <summary>Gets the logger for messages about this shader.</summary>
        internal ILogger Logger { get; init; }

        /// <summary>Gets the renderer context this shader was loaded for.</summary>
        internal RendererContext RendererContext { get; }

        /// <summary>
        /// Gets a value indicating whether material data (textures and params) should be skipped during rendering,
        /// as the source marks with <c>#pragma IgnoreMaterialData</c>.
        /// </summary>
        public bool IgnoreMaterialData { get; init; }

        /// <summary>Gets whether this variant alpha tests, which makes it read the material's color texture.</summary>
        public bool IsAlphaTestVariant => Parameters.GetValueOrDefault(AlphaTestCombo) == 1;

        /// <summary>Gets whether the shader source declares <paramref name="combo"/> as a static combo.</summary>
        public bool DeclaresCombo(string combo) => Defines.ContainsKey(combo);

        /// <summary>Gets whether the program was compiled from Bento.</summary>
        internal bool IsBento => BentoInterface != null;

        /// <summary>Gets this shader's depth only mode, or <see langword="null"/> when it has none.</summary>
        public Shader? DepthMode => DeclaresCombo(DepthModeCombo) ? WithCombo(DepthModeCombo, 1) : null;

        /// <summary>Gets whether this variant shades the back faces of a translucent surface, which are drawn opaque before it.</summary>
        public bool IsInteriorVariant => Parameters.GetValueOrDefault(CullFrontCombo) == 1;

        /// <summary>Gets this shader's variant that shades back faces only, or <see langword="null"/> when it has none.</summary>
        public Shader? InteriorMode => DeclaresCombo(CullFrontCombo) ? WithCombo(CullFrontCombo, 1) : null;

        /// <summary>Gets this shader's alpha test variant when it has one and the material alpha tests, and this shader otherwise.</summary>
        public Shader WithAlphaTest(bool alphaTest)
            => alphaTest && DeclaresCombo(AlphaTestCombo) ? WithCombo(AlphaTestCombo, 1) : this;

        /// <summary>Gets this shader's morphing variant when it has one and the mesh morphs, and this shader otherwise.</summary>
        public Shader WithMorph(bool morphed)
            => morphed && DeclaresCombo(MorphCombo) ? WithCombo(MorphCombo, 1) : this;

        /// <summary>Gets this shader's quad overdraw counting mode, a depth only mode that also counts the overdraw, or <see langword="null"/> when it has none.</summary>
        public Shader? OverdrawMode => DeclaresCombo(DepthModeCombo) ? WithCombo(DepthModeCombo, 2) : null;

        /// <summary>Gets whether this variant is for a material that writes its own bloom amount, which the bloom threshold reads per pixel.</summary>
        public bool OverridesBloomAmount => overridesBloomAmount ??= DeclaresCombo(OverrideBloomAmountCombo) && Parameters.GetValueOrDefault(OverrideBloomAmountCombo) == 1;

        /// <summary>Gets this shader's mode that writes the bloom amount of a surface instead of shading it, or <see langword="null"/> when it has none.</summary>
        public Shader? BloomAmountMode => OverridesBloomAmount && DeclaresCombo(DepthModeCombo) ? WithCombo(DepthModeCombo, 3) : null;

        private bool? overridesBloomAmount;

        /// <summary>The static combo that selects the depth only mode (1), quad overdraw counting mode (2) or bloom amount mode (3) of a material shader.</summary>
        public const string DepthModeCombo = "S_MODE_DEPTH";

        /// <summary>The static combo of a material that sets the bloom amount of its pixels.</summary>
        public const string OverrideBloomAmountCombo = "F_OVERRIDE_BLOOM_AMOUNT";

        /// <summary>The dynamic combo that makes a translucent surface shade its back faces only.</summary>
        public const string CullFrontCombo = "D_CULL_FRONT";

        /// <summary>The static combo that turns on alpha testing.</summary>
        public const string AlphaTestCombo = "F_ALPHA_TEST";

        /// <summary>The dynamic combo that reads the morph composite atlas, set on meshes with morph data.</summary>
        public const string MorphCombo = "D_MORPH";

        private readonly ShaderLoader shaderLoader;
        private Dictionary<(string Combo, byte Value), Shader>? variants;

        /// <summary>Gets this shader with one combo set differently, cached. Chain the calls to move more than one.</summary>
        public Shader WithCombo(string combo, byte value)
        {
            if (Parameters.GetValueOrDefault(combo) == value)
            {
                return this;
            }

            variants ??= [];

            if (!variants.TryGetValue((combo, value), out var variant))
            {
                var combos = new Dictionary<string, byte>(Parameters, StringComparer.Ordinal)
                {
                    [combo] = value,
                };

                variant = shaderLoader.LoadShader(Name, combos);
                variants.Add((combo, value), variant);
            }

            return variant;
        }

        /// <summary>Gets the locations this program reads, as a mask. Checked in <see cref="VertexArray"/>.</summary>
        public int RequiredAttributes { get; private set; }

        /// <summary>Gets those locations declared as an integer type, which need an integer format.</summary>
        public int IntegerAttributes { get; private set; }

        /// <summary>Gets the renderer shader file this shader was compiled from, without stage or extension (e.g. <c>hlvr/vr_simple</c>).</summary>
        internal string SourceFile { get; init; } = string.Empty;

#if DEBUG
        /// <summary>Gets the shader file name on disk (debug builds only).</summary>
        public required string FileName { get; init; }
#endif

        /// <summary>Initializes a new instance of the <see cref="Shader"/> class.</summary>
        /// <param name="name">The shader name, typically a Source 2 <c>.vfx</c> shader name.</param>
        /// <param name="rendererContext">The renderer context used to access the material loader.</param>
        public Shader(string name, RendererContext rendererContext)
        {
            Name = name;
            NameHash = XxHash32.HashToUInt32(MemoryMarshal.AsBytes(Name.AsSpan()));
            RendererContext = rendererContext;
            Default = new RenderMaterial(this);
            MaterialLoader = rendererContext.MaterialLoader;
            Logger = rendererContext.Logger;
            shaderLoader = rendererContext.ShaderLoader;
        }

        /// <summary>Ensures the shader program has been linked and its uniforms have been cached.</summary>
        /// <returns><see langword="true"/> if the shader linked successfully; otherwise <see langword="false"/>.</returns>
        public bool EnsureLoaded()
        {
            if (!IsLoaded)
            {
                IsLoaded = true;

                GL.GetProgram(Program, GetProgramParameterName.LinkStatus, out var linkStatus);
                IsValid = linkStatus == 1;
                FailureLog = IsValid ? null : GetFailureLog();

                DetachAndDeleteShaderObjects();

                if (IsValid)
                {
                    StoreUniformLocations();
                    StoreRequiredAttributes();

#if DEBUG
                    VerifyGlobalsLayout();
#endif
                }
                else
                {
                    ShaderLoader.ThrowLinkFailure(this);
                }
            }

            return IsValid;
        }

        /// <summary>Gets the compile and link log of a program that failed to link, once <see cref="EnsureLoaded"/> has run.</summary>
        public string? FailureLog { get; private set; }
        private string GetFailureLog()
        {
            var log = new StringBuilder();

            foreach (var obj in ShaderObjects)
            {
                GL.GetShader(obj, ShaderParameter.CompileStatus, out var compileStatus);

                if (compileStatus != 1)
                {
                    GL.GetShaderInfoLog(obj, out var compileLog);
                    log.AppendLine(compileLog);
                }
            }

            GL.GetProgramInfoLog(Program, out var linkLog);
            log.Append(linkLog);

            return log.ToString();
        }

        private void DetachAndDeleteShaderObjects()
        {
            foreach (var obj in ShaderObjects)
            {
                GL.DetachShader(Program, obj);
                GL.DeleteShader(obj);
            }
        }

        /// <summary>Deletes the program, its default globals buffer, and any stage objects still attached.</summary>
        public void Delete()
        {
            if (Program == 0)
            {
                return;
            }

            if (!IsLoaded)
            {
                DetachAndDeleteShaderObjects();
            }

            GL.DeleteProgram(Program);

            Program = 0;
            IsLoaded = true;
            IsValid = false;

            Default.Delete();
        }

        /// <summary>Caches the attribute locations the linked program reads, and verifies each landed on its <see cref="VertexSlot"/>.</summary>
        private void StoreRequiredAttributes()
        {
            RequiredAttributes = 0;
            IntegerAttributes = 0;

            foreach (var (name, location, type, elements) in GetVertexInputs())
            {
                // A declaration ShaderParser did not stamp is placed by the driver, where no VAO expects it.
                // A custom attribute has no canonical location, its slot comes from the declaring set.
                if (VertexAttributeLocations.Get(name) is var canonical && canonical != -1 && canonical != location)
                {
                    ReportBadAttribute($"Shader '{Name}' has attribute '{name}' at location {location}, but {nameof(VertexSlot)} puts it at {canonical}. Its declaration was not stamped, check that it reads 'in <type> {name};'.");
                }

                // These span a location per element or column, silently taking the slots declared after them
                else if (elements > 1 || IsMatrix(type))
                {
                    ReportBadAttribute($"Shader '{Name}' declares attribute '{name}' as {type}[{elements}], which spans several locations. Vertex attributes have to fit one {nameof(VertexSlot)}.");
                }

                RequiredAttributes |= 1 << location;

                if (IsInteger(type))
                {
                    IntegerAttributes |= 1 << location;
                }
            }
        }

        /// <summary>Stops on an unplaceable attribute in development builds, and only logs in release.</summary>
        private void ReportBadAttribute(string message)
        {
            Logger.LogError("{Message}", message);

#if DEBUG
            throw new ShaderLoader.ShaderCompilerException(message);
#endif
        }

        /// <summary>Names the attributes this program declares at the given locations.</summary>
        public string DescribeAttributes(int locationMask)
        {
            var names = new List<string>();

            foreach (var (name, location, _, _) in GetVertexInputs())
            {
                if ((locationMask & (1 << location)) != 0)
                {
                    names.Add(name);
                }
            }

            return string.Join(", ", names);
        }

        /// <summary>Enumerates the vertex inputs the program reads, with the location, type and element count of each.</summary>
        private IEnumerable<(string Name, int Location, ActiveAttribType Type, int Size)> GetVertexInputs()
        {
            if (BentoInterface != null)
            {
                foreach (var input in BentoInterface.VertexInputs)
                {
                    yield return (input.Name, input.Location, input.Type, input.Size);
                }

                yield break;
            }

            GL.GetProgram(Program, GetProgramParameterName.ActiveAttributes, out var attributeCount);

            for (var i = 0; i < attributeCount; i++)
            {
                GL.GetActiveAttrib(Program, i, 64, out _, out var elements, out var type, out var name);

                var location = GL.GetAttribLocation(Program, name);

                if (location < 0)
                {
                    continue; // A gl_ builtin
                }

                yield return (name, location, type, elements);
            }
        }

        private static bool IsInteger(ActiveAttribType type) => type
            is ActiveAttribType.Int or ActiveAttribType.IntVec2 or ActiveAttribType.IntVec3 or ActiveAttribType.IntVec4
            or ActiveAttribType.UnsignedInt or ActiveAttribType.UnsignedIntVec2 or ActiveAttribType.UnsignedIntVec3 or ActiveAttribType.UnsignedIntVec4;

        private static bool IsMatrix(ActiveAttribType type) => type
            is ActiveAttribType.FloatMat2 or ActiveAttribType.FloatMat3 or ActiveAttribType.FloatMat4
            or ActiveAttribType.FloatMat2x3 or ActiveAttribType.FloatMat2x4
            or ActiveAttribType.FloatMat3x2 or ActiveAttribType.FloatMat3x4
            or ActiveAttribType.FloatMat4x2 or ActiveAttribType.FloatMat4x3;

        private void StoreUniformLocations()
        {
            if (BentoInterface != null)
            {
                StoreBentoSamplers(BentoInterface);
                return;
            }

            var uniforms = GetAllUniformNames();
            var samplers = new List<(string Name, string DriverName, int Size)>();

            foreach (var uniform in uniforms)
            {
                var name = uniform.Name;
                var type = uniform.Type;
                var size = uniform.Size;

                if (IsSampler(type))
                {
                    // Arrays are reported as the name of element 0
                    var isArray = name.EndsWith("[0]", StringComparison.Ordinal);
                    var samplerName = isArray ? name[..^3] : name;
                    samplers.Add((samplerName, name, size));
                }

                if (!name.StartsWith("g_", StringComparison.Ordinal) && !name.StartsWith("F_", StringComparison.Ordinal))
                {
                    continue;
                }

                AddDefaultTexture(name, type, size);
            }

            AssignTextureUnits(samplers);

            // Seeded from the source, where a sampler behind a combo the linker dropped still looks used.
            ReservedTexturesUsed.RemoveWhere(reserved => ActiveUniformLocation(reserved) == -1);
        }

        // A Bento sampler has no location, the texture unit is its binding
        private void StoreBentoSamplers(ShaderLoader.BentoInterface bentoInterface)
        {
            Uniforms.Clear();

            foreach (var (name, binding, type, size) in bentoInterface.Samplers)
            {
                Uniforms[name] = (type, -1, SrgbUniforms.Contains(name));
                textureUnits[name] = binding;

                AddDefaultTexture(name, type, size);
            }

            ReservedTexturesUsed.RemoveWhere(reserved => !Uniforms.ContainsKey(reserved));
        }

        // Textures a material that does not set the sampler is drawn with
        private void AddDefaultTexture(string name, ActiveUniformType type, int size)
        {
            if (size != 1) // arrays
            {
                return;
            }

            var isTexture = type is >= ActiveUniformType.Sampler2D and <= ActiveUniformType.SamplerCube
                or ActiveUniformType.Sampler1DArray or ActiveUniformType.Sampler2DArray;

            if (!isTexture || Default.Textures.ContainsKey(name) || MaterialLoader.IsReservedTexture(name))
            {
                return;
            }

            Default.Textures[name] = type switch
            {
                ActiveUniformType.Sampler1DArray or ActiveUniformType.Sampler2DArray => MaterialLoader.GetDefaultTextureArray(),
                ActiveUniformType.Sampler3D => MaterialLoader.GetDefaultVolume(),
                _ when name.Contains("color", StringComparison.OrdinalIgnoreCase) => MaterialLoader.GetErrorTexture(),
                _ when name.Contains("normal", StringComparison.OrdinalIgnoreCase) => MaterialLoader.GetDefaultNormal(),
                _ when name.Contains("mask", StringComparison.OrdinalIgnoreCase) => MaterialLoader.GetDefaultMask(),
                _ => MaterialLoader.GetErrorTexture(),
            };
        }

        /// <summary>
        /// Points every sampler of this program at a texture unit: reserved samplers at their global slot,
        /// the rest after the reserved slots in name order.
        /// </summary>
        private void AssignTextureUnits(List<(string Name, string DriverName, int Size)> samplers)
        {
            var sizes = new List<(string Name, int Size)>(samplers.Count);

            foreach (var (name, _, size) in samplers)
            {
                sizes.Add((name, size));
            }

            var assigned = AssignTextureUnits(sizes, out var nextUnit);

            foreach (var (name, driverName, size) in samplers)
            {
                var location = ActiveUniformLocation(driverName);
                var firstUnit = assigned[name];
                var units = new int[size];

                for (var i = 0; i < size; i++)
                {
                    units[i] = firstUnit + i;
                }

                GL.ProgramUniform1(Program, location, size, units);
                textureUnits[name] = firstUnit;
            }

#if DEBUG
            if (maxCombinedTextureImageUnits == 0)
            {
                GL.GetInteger(GetPName.MaxCombinedTextureImageUnits, out maxCombinedTextureImageUnits);
            }

            Debug.Assert(nextUnit <= maxCombinedTextureImageUnits,
                $"'{Name}' needs {nextUnit} texture units ({nextUnit - TextureUnitStart} of its own on top of {TextureUnitStart} reserved) but the driver only has {maxCombinedTextureImageUnits}.");
#endif
        }

        /// <summary>Gives each sampler its first texture unit, and sorts <paramref name="samplers"/> by name.</summary>
        /// <param name="samplers">The sampler names with their array sizes.</param>
        /// <param name="nextUnit">The first unit after the ones assigned.</param>
        internal static Dictionary<string, int> AssignTextureUnits(List<(string Name, int Size)> samplers, out int nextUnit)
        {
            samplers.Sort((a, b) => string.CompareOrdinal(a.Name, b.Name));

            var units = new Dictionary<string, int>(samplers.Count);
            nextUnit = TextureUnitStart;

            foreach (var (name, size) in samplers)
            {
                if (MaterialLoader.ReservedTextureSlotByName.TryGetValue(name, out var slot))
                {
                    units[name] = (int)slot;
                    continue;
                }

                units[name] = nextUnit;
                nextUnit += size;
            }

            return units;
        }

        private static bool IsSampler(ActiveUniformType type)
            => type is ActiveUniformType.Sampler2D or ActiveUniformType.Sampler3D or ActiveUniformType.SamplerCube
                or ActiveUniformType.Sampler2DShadow or ActiveUniformType.Sampler2DArray or ActiveUniformType.Sampler2DArrayShadow
                or ActiveUniformType.Sampler2DMultisample or ActiveUniformType.SamplerCubeMapArray;

        private int ActiveUniformLocation(string name)
            => Uniforms.TryGetValue(name, out var uniform) ? uniform.Location : -1;

        /// <summary>Installs this program and the constant buffer holding its own global uniforms.</summary>
        public void Use()
        {
            EnsureLoaded();
            GL.UseProgram(Program);

            Default.BindGlobals(this);
        }

        /// <summary>Sets a packed global uniform in this shader's own constant buffer.</summary>
        /// <remarks>
        /// For shaders drawn without a material. When a material is bound, the draw reads the constant buffer
        /// of the material, so set the value through <see cref="RenderMaterial.SetUniform(string, float)"/> instead.
        /// </remarks>
        public void SetUniform(string name, float value) => Default.SetUniform(name, value);

        /// <inheritdoc cref="SetUniform(string, float)"/>
        public void SetUniform(string name, int value) => Default.SetUniform(name, value);

        /// <inheritdoc cref="SetUniform(string, float)"/>
        public void SetUniform(string name, uint value) => Default.SetUniform(name, value);

        /// <inheritdoc cref="SetUniform(string, float)"/>
        public void SetUniform(string name, bool value) => Default.SetUniform(name, value ? 1L : 0L);

        /// <inheritdoc cref="SetUniform(string, float)"/>
        public void SetUniform(string name, Vector2 value) => Default.SetUniform(name, new Vector4(value, 0f, 0f));

        /// <inheritdoc cref="SetUniform(string, float)"/>
        public void SetUniform(string name, Vector3 value) => Default.SetUniform(name, new Vector4(value, 0f));

        /// <inheritdoc cref="SetUniform(string, float)"/>
        public void SetUniform(string name, Vector4 value) => Default.SetUniform(name, value);

        /// <inheritdoc cref="SetUniform(string, float)"/>
        public void SetUniform(string name, ReadOnlySpan<Vector4> values) => Default.SetUniform(name, values);

        /// <inheritdoc cref="SetUniform(string, float)"/>
        public void SetUniform(string name, Matrix4x4 value) => Default.SetUniform(name, value);

        /// <summary>Holds back the uploads of <see cref="SetUniform(string, float)"/> writes until <see cref="EndUniformUpdate"/>.</summary>
        /// <remarks>Call after <see cref="Use"/>, so the writes of one draw cost a single upload.</remarks>
        public void BeginUniformUpdate() => Default.BeginUniformUpdate();

        /// <summary>Uploads the writes held back since <see cref="BeginUniformUpdate"/> as one range.</summary>
        public void EndUniformUpdate() => Default.EndUniformUpdate();

        /// <summary>Enumerates active uniforms outside uniform blocks, populating the uniform location cache.</summary>
        /// <returns>A sequence of tuples with each uniform's name, index, type, and array size.</returns>
        public IEnumerable<(string Name, int Index, ActiveUniformType Type, int Size)> GetAllUniformNames()
        {
            GL.GetProgram(Program, GetProgramParameterName.ActiveUniforms, out var count);
            GL.GetProgram(Program, GetProgramParameterName.ActiveUniformBlocks, out var uniformBlockCount);

            var isUniformBlockMember = new bool[count];
            var uniformBlockMemberCount = 0;

            for (var i = 0; i < uniformBlockCount; i++)
            {
                GL.GetActiveUniformBlock(Program, i, ActiveUniformBlockParameter.UniformBlockActiveUniforms, out var activeUniformsCount);

                var uniformIndices = new int[activeUniformsCount];
                GL.GetActiveUniformBlock(Program, i, ActiveUniformBlockParameter.UniformBlockActiveUniformIndices, uniformIndices);

                foreach (var uniformIndex in uniformIndices)
                {
                    isUniformBlockMember[uniformIndex] = true;
                }

                uniformBlockMemberCount += activeUniformsCount;
            }

            Uniforms.EnsureCapacity(count - uniformBlockMemberCount);
            Uniforms.Clear();

            for (var i = 0; i < count; i++)
            {
                if (isUniformBlockMember[i])
                {
                    continue;
                }

                var uniformName = GL.GetActiveUniform(Program, i, out var size, out var uniformType);
                var uniformLocation = GL.GetUniformLocation(Program, uniformName);

                if (uniformLocation > -1)
                {
                    Uniforms[uniformName] = new(uniformType, uniformLocation, SrgbUniforms.Contains(uniformName));
                }

                yield return (uniformName, i, uniformType, size);
            }
        }

#if DEBUG
        /// <summary>Checks the offsets <see cref="GlobalsLayout"/> computed against the driver's own std140 layout (debug builds only).</summary>
        private void VerifyGlobalsLayout()
        {
            // A Bento layout is read from the compiler
            if (GlobalsLayout.Size == 0 || BentoInterface != null)
            {
                return;
            }

            var names = new string[GlobalsLayout.Members.Count];
            var expected = new int[names.Length];
            var i = 0;

            foreach (var (name, constant) in GlobalsLayout.Members)
            {
                // The driver names an array by its first element
                names[i] = constant.ArrayLength > 0 ? $"{name}[0]" : name;
                expected[i] = constant.Offset;
                i++;
            }

            var indices = new int[names.Length];
            GL.GetUniformIndices(Program, names.Length, names, indices);

            var offsets = new int[names.Length];
            GL.GetActiveUniforms(Program, names.Length, indices, ActiveUniformParameter.UniformOffset, offsets);

            for (i = 0; i < names.Length; i++)
            {
                // The linker drops members nothing reads, and reports them as an invalid index.
                if (indices[i] == -1)
                {
                    continue;
                }

                System.Diagnostics.Debug.Assert(offsets[i] == expected[i],
                    $"'{names[i]}' is at offset {offsets[i]} in '{Name}', but the layout put it at {expected[i]}.");
            }
        }

#endif

        /// <summary>Returns the OpenGL location of the named uniform, querying the driver and caching the result on first access.</summary>
        /// <param name="name">The uniform variable name.</param>
        /// <returns>The uniform location, or -1 if the uniform does not exist in the program.</returns>
        public int GetUniformLocation(string name)
        {
            // Until it links, every uniform the source declares reads as -1
            EnsureLoaded();

            if (Uniforms.TryGetValue(name, out var locationType))
            {
                return locationType.Location;
            }

            var location = GL.GetUniformLocation(Program, name);

            System.Diagnostics.Debug.Assert(location > -1 || !GlobalsLayout.Members.ContainsKey(name),
                $"'{name}' is packed into {GlobalsLayout.BlockName}, write it with the unnumbered SetUniform overload.");

            Uniforms[name] = (0, location, SrgbUniforms.Contains(name));

            return location;
        }

        /// <summary>Returns the number of scalar components in the named uniform (1 for scalars, 2-4 for vectors).</summary>
        /// <param name="name">The uniform variable name.</param>
        /// <returns>The component count, defaulting to 4 if the uniform is not found in the cache.</returns>
        public int GetRegisterSize(string name)
        {
            if (GlobalsLayout.Members.TryGetValue(name, out var constant))
            {
                return Math.Min(constant.ComponentCount, 4);
            }

            if (Uniforms.TryGetValue(name, out var uniform))
            {
                return uniform.Type switch
                {
                    ActiveUniformType.FloatVec2 or ActiveUniformType.IntVec2 or ActiveUniformType.UnsignedIntVec2 or ActiveUniformType.BoolVec2 => 2,
                    ActiveUniformType.FloatVec3 or ActiveUniformType.IntVec3 or ActiveUniformType.UnsignedIntVec3 or ActiveUniformType.BoolVec3 => 3,
                    ActiveUniformType.FloatVec4 or ActiveUniformType.IntVec4 or ActiveUniformType.UnsignedIntVec4 or ActiveUniformType.BoolVec4 => 4,
                    _ => 1,
                };
            }

            return 4;
        }

        /// <summary>Returns a value indicating whether the named uniform has a boolean type.</summary>
        /// <param name="paramName">The uniform variable name.</param>
        public bool IsBooleanParameter(string paramName)
        {
            if (GlobalsLayout.Members.TryGetValue(paramName, out var constant))
            {
                return constant.Type == GlobalsType.Bool;
            }

            return Uniforms.TryGetValue(paramName, out var uniform) && uniform.Type == ActiveUniformType.Bool;
        }

        /// <summary>Sets a scalar unsigned integer uniform on this program.</summary>
        public void SetUniform1(string name, uint value)
        {
            var uniformLocation = GetUniformLocation(name);
            if (uniformLocation > -1)
            {
                GL.ProgramUniform1((uint)Program, uniformLocation, value);
            }
        }

        /// <summary>Gets this shader built for the given <see cref="MeshSkinning"/>, for passes that replace material shaders.</summary>
        public Shader WithSkinning(MeshSkinning skinning) => WithCombo("D_SKINNING", (byte)skinning);

        /// <summary>Gets the texture unit the named sampler uniform was given at link time.</summary>
        /// <param name="name">The sampler uniform name.</param>
        /// <returns>The texture unit, or -1 if the program has no such sampler.</returns>
        public int GetTextureUnit(string name)
        {
            EnsureLoaded();

            return textureUnits.GetValueOrDefault(name, -1);
        }

        /// <summary>Binds a texture to the unit of the named sampler uniform, returning <see langword="false"/> if the texture or sampler is absent.</summary>
        /// <param name="name">The sampler uniform name.</param>
        /// <param name="texture">The texture to bind.</param>
        /// <returns><see langword="true"/> if the texture was bound; otherwise <see langword="false"/>.</returns>
        public bool SetTexture(string name, RenderTexture? texture)
        {
            if (texture == null)
            {
                return false;
            }

            var unit = GetTextureUnit(name);
            if (unit < 0)
            {
                return false;
            }

            GL.BindTextureUnit(unit, texture.Handle);
            return true;
        }

#if DEBUG
        /// <summary>Hot-reloads this shader by swapping it with a freshly compiled replacement (debug builds only).</summary>
        /// <param name="shader">The newly compiled shader to replace this instance with.</param>
        public void ReplaceWith(Shader shader)
        {
            Delete();

            IsLoaded = false;
            Program = shader.Program;

            System.Diagnostics.Debug.Assert(shader.ShaderObjects.Length == ShaderObjects.Length);

            for (var i = 0; i < shader.ShaderObjects.Length; i++)
            {
                ShaderObjects[i] = shader.ShaderObjects[i];
            }

            BentoInterface = shader.BentoInterface;

            RenderModes.Clear();
            RenderModes.UnionWith(shader.RenderModes);

            // The layout rebuilds the defaults, so the inputs go first
            Expressions = shader.Expressions;
            ExpressionInputs = shader.ExpressionInputs;
            GlobalsLayout = shader.GlobalsLayout;

            ReservedTexturesUsed.Clear();
            ReservedTexturesUsed.UnionWith(shader.ReservedTexturesUsed);

            Uniforms.Clear();
            textureUnits.Clear();
        }
#endif
    }
}
