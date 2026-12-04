using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using static ValveResourceFormat.Renderer.Shaders.ShaderLoader;

namespace ValveResourceFormat.Renderer.Shaders
{
    public partial class ShaderParser
    {
        /// <summary>The file extension of Bento shader source files.</summary>
        public const string BentoExtension = ".bento";

        // Marks a shader that draws every material the same way, as the pragma does in a GLSL shader
        internal const string BentoIgnoreMaterialDataComment = "// IgnoreMaterialData";

        /// <summary>The generated module of vertex input locations, which a Bento vertex shader imports.</summary>
        internal const string BentoAttributesModule = "vertex_attributes";

        /// <summary>The generated module of reserved buffer bindings, which a Bento shader imports.</summary>
        internal const string BentoBufferSlotsModule = "buffer_slots";

        /// <summary>The generated module of reserved texture units, which a Bento shader imports.</summary>
        internal const string BentoTextureSlotsModule = "texture_slots";

        /// <summary>The generated module of render mode ids, which a Bento shader imports.</summary>
        internal const string BentoRenderModesModule = "render_modes";

        // A render mode id reference
        [GeneratedRegex($@"\b{RenderModeDefinePrefix}(?<Name>\w+)")]
        private static partial Regex RegexBentoRenderMode();

        // A vertex input, for example "[[attribute(vertex_attributes::vCOLOR)]] vCOLOR: f32x4,"
        [GeneratedRegex(@"\[\[attribute\([^)]*\)\]\]\s*(?<Name>\w+)\s*:")]
        private static partial Regex RegexBentoAttribute();

        // A texture with trailing annotations, for example "g_tColor: [sampled; 2]f32, // RepresentativeTexture"
        [GeneratedRegex(@"\[\[texture\([^)]*\)\]\]\s*(?<Name>\w+)\s*:[^/\n]*(?://\s*(?<Annotations>.*))?$", RegexOptions.Multiline)]
        private static partial Regex RegexBentoTexture();

        // A member or combo with a default, in a trailing comment, for example "g_bFogEnabled: b32, // Default(true)"
        [GeneratedRegex(@"^\s*(?<Name>\w+)\s*:[^/\n]*//.*\bDefault\((?<Value>[^)]*)\)", RegexOptions.Multiline)]
        private static partial Regex RegexBentoDefault();

        // A member read from sRGB, in a trailing comment, for example "g_vColorTint: f32x3, // SrgbRead(true)"
        [GeneratedRegex(@"^\s*(?<Name>\w+)\s*:[^/\n]*//.*\bSrgbRead\(true\)", RegexOptions.Multiline)]
        private static partial Regex RegexBentoSrgbMember();

        // The declaration a module starts with, for example "module utils;"
        [GeneratedRegex(@"^module\s+\w+\s*;")]
        private static partial Regex RegexBentoModuleDeclaration();

        // A source is a module when its first statement is a module declaration
        private static bool IsBentoModule(TextReader reader)
        {
            while (reader.ReadLine() is { } line)
            {
                var statement = line.AsSpan().Trim();

                if (statement.IsEmpty || statement.StartsWith("//", StringComparison.Ordinal))
                {
                    continue;
                }

                return RegexBentoModuleDeclaration().IsMatch(statement);
            }

            return false;
        }

        // A file is a shader, one file for every stage, unless it is a module
        private static bool IsBentoShaderFile(string name)
        {
            using var stream = TryGetShaderStream(name);

            if (stream == null)
            {
                return false;
            }

            using var reader = new StreamReader(stream);

            return !IsBentoModule(reader);
        }

        /// <summary>A Bento shader file read by <see cref="PreprocessBento(string, ParsedShaderData)"/>.</summary>
        /// <param name="Source">The source text.</param>
        /// <param name="Path">The full path the source was read from.</param>
        internal readonly record struct BentoSource(string Source, string Path);

        /// <summary>
        /// Reads a Bento shader file, and collects its textures and the render
        /// modes it names into <paramref name="parsedData"/>. The source is passed on unchanged.
        /// </summary>
        /// <param name="shaderFile">The shader file name, for example <c>tools_handle.bento</c>.</param>
        /// <param name="parsedData">The data container that accumulates extracted metadata across all stages.</param>
        /// <returns>The source and where it was read from, or <see langword="null"/> when there is no such file.</returns>
        internal static BentoSource? PreprocessBento(string shaderFile, ParsedShaderData parsedData)
        {
            using var stream = TryGetShaderStream(shaderFile);

            if (stream == null)
            {
                return null;
            }

            using var reader = new StreamReader(stream);
            var source = reader.ReadToEnd();

            foreach (Match texture in RegexBentoTexture().Matches(source))
            {
                var name = texture.Groups["Name"].Value;
                var annotations = texture.Groups["Annotations"].Value;
                var srgbRead = annotations.Contains("SrgbRead(true)", StringComparison.Ordinal);
                var samplerUserConfig = annotations.Contains("Sampler(UserConfig)", StringComparison.Ordinal);
                var representativeTexture = annotations.Contains("RepresentativeTexture", StringComparison.Ordinal);
                var lineNumber = source.AsSpan(0, texture.Index).Count('\n') + 1;

                AddUniformAnnotations(parsedData, name, isSampler: true, srgbRead, samplerUserConfig, representativeTexture, shaderFile, lineNumber);
                parsedData.BentoTextures.Add(name);
            }

            AddBentoDefaults(source, parsedData);
            AddBentoRenderModes(source, parsedData);

            var path = ShaderSourceDirectory == null
                ? shaderFile
                : System.IO.Path.GetFullPath(System.IO.Path.Combine(ShaderSourceDirectory, shaderFile));

            return new BentoSource(source, path);
        }

        /// <summary>
        /// Adds the modules every Bento shader of <paramref name="parsedData"/> can import without a file: the texture
        /// units, the render mode ids, and the built in shader modules when the shader folder is only embedded.
        /// </summary>
        internal static void AddBentoModules(ParsedShaderData parsedData)
        {
            foreach (var (name, source) in SharedBentoModules.Value)
            {
                parsedData.BentoModules[name] = source;
            }

            parsedData.BentoModules[BentoTextureSlotsModule] = BuildBentoTextureSlotsModule(parsedData);
        }

        // Reads the member and combo defaults and the sRGB members a source declares
        private static void AddBentoDefaults(string source, ParsedShaderData parsedData)
        {
            foreach (Match declaration in RegexBentoDefault().Matches(source))
            {
                parsedData.BentoDefaults[declaration.Groups["Name"].Value] = declaration.Groups["Value"].Value;
            }

            foreach (Match member in RegexBentoSrgbMember().Matches(source))
            {
                parsedData.SrgbUniforms.Add(member.Groups["Name"].Value);
            }
        }

        // Registers the render modes a source references
        private static void AddBentoRenderModes(string source, ParsedShaderData parsedData)
        {
            foreach (Match renderMode in RegexBentoRenderMode().Matches(source))
            {
                parsedData.RenderModes.Add(renderMode.Groups["Name"].Value);
            }
        }

        /// <summary>Reads the defaults and render modes of the modules a shader imports, which are the files it depends on and the embedded modules.</summary>
        /// <param name="parsedData">The data container that accumulates extracted metadata across all stages.</param>
        /// <param name="dependencies">The files the compiled shader was built from, which start with the shader file itself.</param>
        internal static void AddBentoModuleDefaults(ParsedShaderData parsedData, string[] dependencies)
        {
            for (var i = 1; i < dependencies.Length; i++)
            {
                var source = File.ReadAllText(dependencies[i]);

                AddBentoDefaults(source, parsedData);
                AddBentoRenderModes(source, parsedData);
            }

            foreach (var (name, source) in parsedData.BentoModules)
            {
                AddBentoDefaults(source, parsedData);

                // The render mode module declares every mode, not the ones a shader reads
                if (name != BentoRenderModesModule)
                {
                    AddBentoRenderModes(source, parsedData);
                }
            }
        }

        /// <summary>Gets the default of a Bento combo, which is 0 unless the field has a <c>Default</c> annotation.</summary>
        internal static byte GetBentoComboDefault(ParsedShaderData parsedData, BentoFeatureField field)
        {
            if (!parsedData.BentoDefaults.TryGetValue(field.Combo, out var text))
            {
                return 0;
            }

            if (!ValueParsing.TryParseInt(text, out var value) || value < field.Low || value > field.Max)
            {
                throw new ShaderCompilerException($"Combo '{field.Combo}' has the default '{text}', which is not in {field.Low}..{field.Max}");
            }

            return (byte)value;
        }

        // Gives the vertex inputs of a source their locations in the attributes module
        internal static void AddBentoAttributes(string source, ParsedShaderData parsedData)
        {
            var names = new List<string>();

            foreach (Match attribute in RegexBentoAttribute().Matches(source))
            {
                names.Add(attribute.Groups["Name"].Value);
            }

            var locations = VertexAttributeLocations.Allocate(names);
            var module = new StringBuilder($"module {BentoAttributesModule};\n\n");
            var sortedNames = new List<string>(locations.Keys);

            sortedNames.Sort(StringComparer.Ordinal);

            foreach (var name in sortedNames)
            {
                var location = locations[name];

                parsedData.BentoAttributes[location] = name;
                module.Append(CultureInfo.InvariantCulture, $"export const {name}: u32 = {location};\n");
            }

            parsedData.BentoModules[BentoAttributesModule] = module.ToString();
        }

        // A constant per reserved buffer binding, named like the slot
        private static string BuildBentoBufferSlotsModule()
        {
            var module = new StringBuilder($"module {BentoBufferSlotsModule};\n\n");

            foreach (var name in Enum.GetNames<ReservedBufferSlots>())
            {
                var slot = (int)Enum.Parse<ReservedBufferSlots>(name);

                module.Append(CultureInfo.InvariantCulture, $"export const {name}: u32 = {slot};\n");
            }

            return module.ToString();
        }

        // A constant per sampler with its texture unit, the other samplers following the reserved ones
        private static string BuildBentoTextureSlotsModule(ParsedShaderData parsedData)
        {
            var module = new StringBuilder($"module {BentoTextureSlotsModule};\n\n");
            var names = new List<string>(MaterialLoader.ReservedTextureSlotByName.Keys);

            names.Sort(StringComparer.Ordinal);

            foreach (var name in names)
            {
                var slot = (int)MaterialLoader.ReservedTextureSlotByName[name];

                module.Append(CultureInfo.InvariantCulture, $"export const {name}: u32 = {slot};\n");
            }

            var samplers = new List<(string Name, int Size)>(parsedData.BentoTextures.Count);

            foreach (var name in parsedData.BentoTextures)
            {
                samplers.Add((name, 1));
            }

            var units = Shader.AssignTextureUnits(samplers, out _);

            foreach (var (name, unit) in units)
            {
                parsedData.BentoSamplers[unit] = name;

                if (!MaterialLoader.IsReservedTexture(name))
                {
                    module.Append(CultureInfo.InvariantCulture, $"export const {name}: u32 = {unit};\n");
                }
            }

            return module.ToString();
        }

        // A constant per render mode with its shader id
        private static string BuildBentoRenderModesModule()
        {
            var module = new StringBuilder($"module {BentoRenderModesModule};\n\n");

            foreach (var renderMode in RenderModes.Items)
            {
                if (renderMode.IsHeader)
                {
                    continue;
                }

                var id = RenderModes.GetOrAddShaderId(renderMode.Name);

                module.Append(CultureInfo.InvariantCulture, $"export const {RenderModeDefinePrefix}{renderMode.Name}: i32 = {id};\n");
            }

            return module.ToString();
        }

        // Modules every Bento shader shares, with the embedded ones that cannot be imported as files
        private static readonly Lazy<Dictionary<string, string>> SharedBentoModules = new(BuildSharedBentoModules);

        private static Dictionary<string, string> BuildSharedBentoModules()
        {
            var modules = new Dictionary<string, string>
            {
                [BentoBufferSlotsModule] = BuildBentoBufferSlotsModule(),
                [BentoRenderModesModule] = BuildBentoRenderModesModule(),
            };

            if (ShaderSourceDirectory == null)
            {
                AddEmbeddedBentoModules(modules);
            }

            return modules;
        }

        private static void AddEmbeddedBentoModules(Dictionary<string, string> modules)
        {
            var assembly = typeof(ShaderParser).Assembly;

            foreach (var resource in assembly.GetManifestResourceNames())
            {
                if (!resource.StartsWith(ShaderDirectory, StringComparison.Ordinal)
                || !resource.EndsWith(BentoExtension, StringComparison.Ordinal))
                {
                    continue;
                }

                using var stream = assembly.GetManifestResourceStream(resource)!;
                using var reader = new StreamReader(stream);
                var source = reader.ReadToEnd();

                if (!IsBentoModule(new StringReader(source)))
                {
                    continue;
                }

                var moduleName = resource[..^BentoExtension.Length];
                moduleName = moduleName[(moduleName.LastIndexOf('.', StringComparison.Ordinal) + 1)..];

                modules[moduleName] = source;
            }
        }

        private static GlobalsType GetBentoGlobalsType(string type, string name) => type switch
        {
            "f32" => GlobalsType.Float,
            "i32" => GlobalsType.Int,
            "u32" => GlobalsType.Uint,
            "b32" => GlobalsType.Bool,
            "f32x2" => GlobalsType.Vec2,
            "f32x3" => GlobalsType.Vec3,
            "f32x4" => GlobalsType.Vec4,
            _ => throw new ShaderCompilerException($"Material member '{name}' has type '{type}', which cannot be packed"),
        };

        /// <summary>
        /// Reads the members of the struct bound at the globals slot, which are the material uniforms, and their
        /// offsets from the std140 layout the Bento compiler gave them.
        /// </summary>
        internal static GlobalsLayout BuildBentoGlobalsLayout(ParsedShaderData parsedData, IEnumerable<ShokadoGlobal> globals)
        {
            var members = new List<GlobalsMember>();
            var size = 0;

            foreach (var global in globals)
            {
                if (global.Binding != (int)ReservedBufferSlots.Globals)
                {
                    continue;
                }

                size = Math.Max(size, MathUtils.AlignUp(global.Size, 16));

                for (var i = 0; i < global.MemberNames.Length; i++)
                {
                    var name = global.MemberNames[i];
                    var type = GetBentoGlobalsType(global.MemberTypes[i], name);

                    parsedData.Uniforms.Add(name);
                    members.Add(new GlobalsMember(name, type, global.MemberOffsets[i]));
                }
            }

            if (members.Count == 0)
            {
                return GlobalsLayout.Empty;
            }

            var initializers = new Dictionary<string, string>();

            foreach (var member in members)
            {
                if (parsedData.BentoDefaults.TryGetValue(member.Name, out var value))
                {
                    initializers[member.Name] = $"({value})";
                }
            }

            return new GlobalsLayout(members, size, initializers);
        }
    }
}
