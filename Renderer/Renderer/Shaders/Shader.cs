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

        /// <summary>Gets the sampler uniforms the source declares, by name, including those behind combos this variant does not enable.</summary>
        public IReadOnlyDictionary<string, ShaderLoader.SamplerDeclaration> Samplers
        {
            get;
            internal set
            {
                field = value;
                SetReservedSamplerReads(linked: false);
            }
        } = new Dictionary<string, ShaderLoader.SamplerDeclaration>();

        /// <summary>Gets whether the program samples <c>g_tSceneColor</c>, from its declaration until <see cref="EnsureLoaded"/> links it.</summary>
        public bool ReadsSceneColor { get; private set; }

        /// <summary>Gets whether the program samples <c>g_tSceneDepth</c>, from its declaration until <see cref="EnsureLoaded"/> links it.</summary>
        public bool ReadsSceneDepth { get; private set; }

        /// <summary>Gets whether the program samples <c>g_tSsao</c>, from its declaration until <see cref="EnsureLoaded"/> links it.</summary>
        public bool ReadsSsao { get; private set; }

        // Declared samplers until linked, then those whose row uniform the linker kept
        private void SetReservedSamplerReads(bool linked)
        {
            ReadsSceneColor = ReadsReservedSampler(ShaderParser.SceneColorSampler, linked);
            ReadsSceneDepth = ReadsReservedSampler(ShaderParser.SceneDepthSampler, linked);
            ReadsSsao = ReadsReservedSampler(ShaderParser.SsaoSampler, linked);
        }

        private bool ReadsReservedSampler(string name, bool linked)
            => linked ? Uniforms.ContainsKey(string.Concat(name, ShaderParser.ReservedRowSuffix)) : Samplers.ContainsKey(name);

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

        private readonly Dictionary<string, (ActiveUniformType Type, int Location, bool SrgbRead)> Uniforms = [];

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
            GL.GetProgram(Program, GetProgramParameterName.ActiveAttributes, out var attributeCount);

            RequiredAttributes = 0;
            IntegerAttributes = 0;

            for (var i = 0; i < attributeCount; i++)
            {
                GL.GetActiveAttrib(Program, i, 64, out _, out var elements, out var type, out var name);

                var location = GL.GetAttribLocation(Program, name);

                if (location < 0)
                {
                    continue; // A gl_ builtin
                }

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
            GL.GetProgram(Program, GetProgramParameterName.ActiveAttributes, out var attributeCount);

            var names = new List<string>();

            for (var i = 0; i < attributeCount; i++)
            {
                GL.GetActiveAttrib(Program, i, 64, out _, out _, out _, out var name);

                var location = GL.GetAttribLocation(Program, name);

                if (location >= 0 && (locationMask & (1 << location)) != 0)
                {
                    names.Add(name);
                }
            }

            return string.Join(", ", names);
        }

        private static bool IsInteger(ActiveAttribType type) => type
            is ActiveAttribType.Int or ActiveAttribType.IntVec2 or ActiveAttribType.IntVec3 or ActiveAttribType.IntVec4
            or ActiveAttribType.UnsignedInt or ActiveAttribType.UnsignedIntVec2 or ActiveAttribType.UnsignedIntVec3 or ActiveAttribType.UnsignedIntVec4;

        private static bool IsMatrix(ActiveAttribType type) => type
            is ActiveAttribType.FloatMat2 or ActiveAttribType.FloatMat3 or ActiveAttribType.FloatMat4
            or ActiveAttribType.FloatMat2x3 or ActiveAttribType.FloatMat2x4
            or ActiveAttribType.FloatMat3x2 or ActiveAttribType.FloatMat3x4
            or ActiveAttribType.FloatMat4x2 or ActiveAttribType.FloatMat4x3;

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

        /// <summary>Replaces the placeholder entries of <see cref="UniformNames"/> with the active uniforms outside uniform blocks and their locations.</summary>
        private void StoreUniformLocations()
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

                var uniformName = GL.GetActiveUniform(Program, i, out _, out var uniformType);
                var uniformLocation = GL.GetUniformLocation(Program, uniformName);

                if (uniformLocation > -1)
                {
                    Uniforms[uniformName] = new(uniformType, uniformLocation, SrgbUniforms.Contains(uniformName));
                }
            }

            SetReservedSamplerReads(linked: true);
        }

#if DEBUG
        /// <summary>Checks the offsets <see cref="GlobalsLayout"/> computed against the driver's own std140 layout (debug builds only).</summary>
        private void VerifyGlobalsLayout()
        {
            if (GlobalsLayout.Size == 0)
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

        /// <summary>Points a sampler at a texture with its <see cref="RenderTexture.DefaultSampler"/>, returning <see langword="false"/> if the texture or sampler is absent.</summary>
        /// <param name="name">The sampler uniform name.</param>
        /// <param name="texture">The texture to read.</param>
        /// <returns><see langword="true"/> if the shader declares the sampler and the texture exists; otherwise <see langword="false"/>.</returns>
        public bool SetTexture(string name, RenderTexture? texture)
            => texture != null && SetTexture(name, new TextureBinding(texture));

        /// <summary>Points a sampler at a texture for draws without a material, returning <see langword="false"/> if the source does not declare it.</summary>
        /// <remarks>
        /// A reserved sampler rewrites its <see cref="ReservedTextureSlots"/> row for every shader. Any other sampler
        /// is set on <see cref="Default"/>, see <see cref="SetUniform(string, float)"/>.
        /// </remarks>
        /// <param name="name">The sampler uniform name.</param>
        /// <param name="texture">The texture view and sampler state to read.</param>
        /// <returns><see langword="true"/> if the shader declares the sampler; otherwise <see langword="false"/>.</returns>
        public bool SetTexture(string name, TextureBinding texture)
        {
            if (!Samplers.TryGetValue(name, out var sampler))
            {
                return false;
            }

            if (sampler.ReservedSlot is { } reservedSlot)
            {
                RendererContext.BindlessTable.Rewrite(reservedSlot, texture);
            }
            else
            {
                Default.SetTexture(sampler, texture);
            }

            RendererContext.BindlessTable.Upload();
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

            RenderModes.Clear();
            RenderModes.UnionWith(shader.RenderModes);

            // The layout rebuilds the defaults, so the inputs go first
            Expressions = shader.Expressions;
            ExpressionInputs = shader.ExpressionInputs;
            GlobalsLayout = shader.GlobalsLayout;
            Samplers = shader.Samplers;

            Uniforms.Clear();
        }
#endif
    }
}
