using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace ValveResourceFormat.Renderer.Shaders
{
    /// <summary>The shader extensions of the GL context, as the bits of the shim's <c>glOptions</c>.</summary>
    [Flags]
    internal enum ShokadoGlOptions : uint
    {
        None = 0,
        DemoteToHelperInvocation = 1 << 0,
        IntegerDotProduct = 1 << 1,
        ShaderIntegerFunctions2 = 1 << 2,
        ShaderTrinaryMinmax = 1 << 3,
        ShaderAtomicFloat = 1 << 4,
        ShaderAtomicFloat2 = 1 << 5,
        ShaderAtomicInt64 = 1 << 6,
        ShaderSubgroupRotate = 1 << 7,
    }

    [StructLayout(LayoutKind.Sequential)]
    internal unsafe struct NativeGlobal
    {
        public byte* Name;
        public uint Binding;
        public uint FirstMember;
        public uint MemberCount;
        public ulong TypeSize;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal unsafe struct NativeMember
    {
        public byte* Name;
        public byte* TypeName;
        public ulong Offset;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal unsafe struct NativeEntry
    {
        public byte* Name;
        public int Stage;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal unsafe struct NativeFeatureField
    {
        public byte* Feature;
        public byte* Name;
        public int Kind;
        public uint Low;
        public uint Max;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct NativeInput
    {
        public int Kind;
        public uint Binding;
        public uint Length;
        public int Scalar;
        public uint Components;
        public uint Dimensions;
        public int Layered;
        public int Multisampled;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal unsafe struct NativeReflection
    {
        public NativeGlobal* Globals;
        public NativeMember* Members;
        public NativeEntry* Entries;
        public NativeFeatureField* Features;
        public int GlobalCount;
        public int MemberCount;
        public int EntryCount;
        public int FeatureCount;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal unsafe struct NativeSource
    {
        public byte* Path;
        public byte* Data;
        public nuint Length;
        public int IsBytecode;
    }

    internal static unsafe partial class ShokadoNative
    {
        private const string Library = "shokado_shim";

        [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
        public static partial nint skd_shim_compile(byte* source, nuint length, string fileName, delegate* unmanaged<void*, byte*, nuint, NativeSource*, int> resolve, void* udata, byte** errorOut);

        [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
        public static partial int skd_shim_generate(nint module, string entry, uint* featureValues, ShokadoGlOptions glOptions, uint** spirvOut, nuint* wordCountOut, NativeInput** inputsOut, int* inputCountOut, byte** errorOut);

        [LibraryImport(Library)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
        public static partial NativeReflection* skd_shim_reflect(nint module);

        [LibraryImport(Library)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
        public static partial void skd_shim_free(void* pointer);

        [LibraryImport(Library)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
        public static partial void skd_shim_module_free(nint module);
    }

    /// <summary>A constant buffer global of a Bento module.</summary>
    /// <param name="Name">The declared name.</param>
    /// <param name="Binding">The buffer binding.</param>
    /// <param name="Size">The size in bytes.</param>
    /// <param name="MemberNames">The member names of the struct, in declaration order.</param>
    /// <param name="MemberTypes">The Bento type of each member.</param>
    /// <param name="MemberOffsets">The byte offset of each member.</param>
    internal readonly record struct ShokadoGlobal(string Name, int Binding, int Size, string[] MemberNames, string[] MemberTypes, int[] MemberOffsets);

    /// <summary>Finds the modules a Bento source imports, and holds what the shim reads of them while it compiles.</summary>
    internal sealed unsafe class ShokadoImports(IReadOnlyList<string> includeDirectories, IReadOnlyDictionary<string, string> generatedModules) : IDisposable
    {
        private static readonly string[] Extensions = [".bento", ".sbc"];

        private readonly List<nint> allocations = [];

        /// <summary>The full paths of the module files found.</summary>
        public List<string> Files { get; } = [];

        /// <summary>The <c>skd_shim_resolve</c> callback, with a <see cref="GCHandle"/> of the imports as <paramref name="udata"/>.</summary>
        [UnmanagedCallersOnly]
        public static int Resolve(void* udata, byte* name, nuint nameLength, NativeSource* source)
        {
            var imports = (ShokadoImports)GCHandle.FromIntPtr((nint)udata).Target!;

            return imports.Find(Encoding.UTF8.GetString(name, (int)nameLength), source) ? 1 : 0;
        }

        // A generated module comes before a file, and source before bytecode
        private bool Find(string name, NativeSource* source)
        {
            if (generatedModules.TryGetValue(name, out var text))
            {
                Fill(source, $"<memory>/{name}.bento", Encoding.UTF8.GetBytes(text));
                return true;
            }

            foreach (var directory in includeDirectories)
            {
                foreach (var extension in Extensions)
                {
                    var path = Path.GetFullPath(Path.Combine(directory, name + extension));

                    if (!File.Exists(path))
                    {
                        continue;
                    }

                    byte[] data;

                    // An exception must not leave this unmanaged callback, so an unreadable file reads as missing
                    try
                    {
                        data = File.ReadAllBytes(path);
                    }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                    {
                        continue;
                    }

                    Fill(source, path.Replace('\\', '/'), data);
                    source->IsBytecode = extension == ".sbc" ? 1 : 0;
                    Files.Add(path);
                    return true;
                }
            }

            return false;
        }

        private void Fill(NativeSource* source, string path, byte[] data)
        {
            source->Path = Copy(Encoding.UTF8.GetBytes(path));
            source->Data = Copy(data);
            source->Length = (nuint)data.Length;
            source->IsBytecode = 0;
        }

        // A NUL terminated native copy, freed on dispose
        private byte* Copy(byte[] bytes)
        {
            var copy = (byte*)NativeMemory.Alloc((nuint)bytes.Length + 1);

            bytes.CopyTo(new Span<byte>(copy, bytes.Length));
            copy[bytes.Length] = 0;
            allocations.Add((nint)copy);

            return copy;
        }

        public void Dispose()
        {
            foreach (var allocation in allocations)
            {
                NativeMemory.Free((void*)allocation);
            }

            allocations.Clear();
        }
    }

    /// <summary>The scalar type of a vertex attribute.</summary>
    internal enum ShokadoScalar
    {
        /// <summary>A type with no GL attribute type.</summary>
        None,

        /// <summary>A 32 bit float.</summary>
        Float,

        /// <summary>A 32 bit signed integer.</summary>
        Int,

        /// <summary>A 32 bit unsigned integer.</summary>
        UnsignedInt,
    }

    /// <summary>A vertex attribute of an entry point.</summary>
    /// <param name="Location">The attribute location.</param>
    /// <param name="Scalar">The scalar type.</param>
    /// <param name="Components">The component count, 1 to 4.</param>
    /// <param name="Size">The element count, 1 for a non-array.</param>
    internal readonly record struct ShokadoAttribute(int Location, ShokadoScalar Scalar, int Components, int Size);

    /// <summary>A sampled texture of an entry point.</summary>
    /// <param name="Binding">The binding, which is its texture unit.</param>
    /// <param name="Dimensions">The dimension count, or 6 for a cube.</param>
    /// <param name="Layered">Whether the texture is an array of layers.</param>
    /// <param name="Multisampled">Whether the texture is multisampled.</param>
    /// <param name="Size">The element count, 1 for a non-array.</param>
    internal readonly record struct ShokadoTexture(int Binding, int Dimensions, bool Layered, bool Multisampled, int Size);

    /// <summary>The SPIR-V of one entry point, with the attributes and textures it declares for the feature set.</summary>
    /// <param name="Spirv">The SPIR-V words.</param>
    /// <param name="Attributes">The vertex attributes.</param>
    /// <param name="Textures">The sampled textures.</param>
    internal readonly record struct ShokadoStage(uint[] Spirv, List<ShokadoAttribute> Attributes, List<ShokadoTexture> Textures);

    /// <summary>An entry point of a Bento module.</summary>
    /// <param name="Name">The declared function name.</param>
    /// <param name="Stage">The stage the entry point runs in.</param>
    internal readonly record struct ShokadoEntry(string Name, ShaderProgramType Stage);

    /// <summary>A Bento source compiled by the shokado shim library.</summary>
    internal sealed unsafe class ShokadoModule : IDisposable
    {
        private const int VertexStage = 1;
        private const int FragmentStage = 2;
        private const int ComputeStage = 3;

        private const int BooleanFeature = 1;
        private const int DomainFeature = 2;

        private const int AttributeInput = 1;

        private const int FloatScalar = 1;
        private const int IntScalar = 2;
        private const int UnsignedIntScalar = 3;

        private readonly Lock gate = new();
        private nint handle;
        private int users;
        private bool retired;

        private ShokadoModule(nint handle, string[] dependencies)
        {
            var reflection = ShokadoNative.skd_shim_reflect(handle);

            this.handle = handle;
            Dependencies = dependencies;
            Entries = ReadEntries(reflection);
            Features = ReadFeatures(reflection);
        }

        /// <summary>The fields of the feature blocks of the linked program, in declaration order.</summary>
        public ShaderLoader.BentoFeatureField[] Features { get; }

        /// <summary>The entry points of the module that have a body, in declaration order.</summary>
        public ShokadoEntry[] Entries { get; }

        /// <summary>The full paths of the module file and the files it imports.</summary>
        public string[] Dependencies { get; }

        /// <summary>Parses and analyses one Bento source, and links the modules it imports.</summary>
        /// <param name="fullPath">The full path of the file.</param>
        /// <param name="source">The source text.</param>
        /// <param name="includeDirectories">Where <c>import name;</c> looks for <c>name.bento</c> or <c>name.sbc</c>, in order.</param>
        /// <param name="generatedModules">Module source text by module name, which <c>import name;</c> finds before any file.</param>
        public static ShokadoModule Compile(string fullPath, string source, IReadOnlyList<string> includeDirectories, IReadOnlyDictionary<string, string> generatedModules)
        {
            using var imports = new ShokadoImports(includeDirectories, generatedModules);
            var importsHandle = GCHandle.Alloc(imports);
            var sourceText = Encoding.UTF8.GetBytes(source);
            byte* error = null;
            nint module;

            try
            {
                fixed (byte* sourcePointer = sourceText)
                {
                    module = ShokadoNative.skd_shim_compile(sourcePointer, (nuint)sourceText.Length, fullPath, &ShokadoImports.Resolve, (void*)GCHandle.ToIntPtr(importsHandle), &error);
                }
            }
            finally
            {
                importsHandle.Free();
            }

            if (module == 0)
            {
                throw new ShaderLoader.ShaderCompilerException(ReadAndFree(error));
            }

            try
            {
                return new ShokadoModule(module, [Path.GetFullPath(fullPath), .. imports.Files]);
            }
            catch
            {
                ShokadoNative.skd_shim_module_free(module);
                throw;
            }
        }

        private static ShokadoEntry[] ReadEntries(NativeReflection* reflection)
        {
            var entries = reflection->Entries;
            var result = new ShokadoEntry[reflection->EntryCount];

            for (var i = 0; i < result.Length; i++)
            {
                var name = Marshal.PtrToStringUTF8((nint)entries[i].Name)!;
                var stage = entries[i].Stage switch
                {
                    VertexStage => ShaderProgramType.Vertex,
                    FragmentStage => ShaderProgramType.Fragment,
                    ComputeStage => ShaderProgramType.Compute,
                    _ => throw new ShaderLoader.ShaderCompilerException($"Entry point '{name}' has an unknown stage"),
                };

                result[i] = new ShokadoEntry(name, stage);
            }

            return result;
        }

        private static ShaderLoader.BentoFeatureField[] ReadFeatures(NativeReflection* reflection)
        {
            var fields = reflection->Features;
            var result = new ShaderLoader.BentoFeatureField[reflection->FeatureCount];

            for (var i = 0; i < result.Length; i++)
            {
                var feature = Marshal.PtrToStringUTF8((nint)fields[i].Feature)!;
                var name = Marshal.PtrToStringUTF8((nint)fields[i].Name)!;

                result[i] = fields[i].Kind switch
                {
                    BooleanFeature => new ShaderLoader.BentoFeatureField(name, IsBoolean: true, Max: 1),
                    DomainFeature => new ShaderLoader.BentoFeatureField(name, IsBoolean: false, (int)fields[i].Max, (int)fields[i].Low),
                    _ => throw new ShaderLoader.ShaderCompilerException($"Feature field '{name}' of '{feature}' is neither a boolean nor a domain"),
                };
            }

            return result;
        }

        /// <summary>Generates the OpenGL SPIR-V words for one feature set, and lists the attributes and textures the entry point declares. Safe to call from several threads.</summary>
        /// <param name="entry">The name of the entry point to generate.</param>
        /// <param name="values">The value of each field of <see cref="Features"/>, in that order.</param>
        /// <exception cref="ObjectDisposedException">The module was retired.</exception>
        public ShokadoStage Generate(string entry, uint[] values)
        {
            Acquire();

            try
            {
                return GenerateLeased(entry, values);
            }
            finally
            {
                Release();
            }
        }

        private ShokadoStage GenerateLeased(string entry, uint[] values)
        {
            uint* words = null;
            nuint wordCount = 0;
            NativeInput* inputs = null;
            var inputCount = 0;
            byte* error = null;
            int result;

            fixed (uint* featureValues = values)
            {
                result = ShokadoNative.skd_shim_generate(handle, entry, featureValues, GLEnvironment.ShaderGenerationOptions, &words, &wordCount, &inputs, &inputCount, &error);
            }

            if (result != 0)
            {
                throw new ShaderLoader.ShaderCompilerException(ReadAndFree(error));
            }

            var spirv = new ReadOnlySpan<uint>(words, (int)wordCount).ToArray();
            var attributes = new List<ShokadoAttribute>();
            var textures = new List<ShokadoTexture>();

            for (var i = 0; i < inputCount; i++)
            {
                var input = inputs[i];

                if (input.Kind == AttributeInput)
                {
                    var scalar = input.Scalar switch
                    {
                        FloatScalar => ShokadoScalar.Float,
                        IntScalar => ShokadoScalar.Int,
                        UnsignedIntScalar => ShokadoScalar.UnsignedInt,
                        _ => ShokadoScalar.None,
                    };

                    attributes.Add(new ShokadoAttribute((int)input.Binding, scalar, (int)input.Components, (int)input.Length));
                }
                else
                {
                    textures.Add(new ShokadoTexture((int)input.Binding, (int)input.Dimensions, input.Layered != 0, input.Multisampled != 0, (int)input.Length));
                }
            }

            ShokadoNative.skd_shim_free(words);
            ShokadoNative.skd_shim_free(inputs);

            return new ShokadoStage(spirv, attributes, textures);
        }

        /// <summary>Lists the bound globals of the module.</summary>
        /// <exception cref="ObjectDisposedException">The module was retired.</exception>
        public List<ShokadoGlobal> Reflect()
        {
            Acquire();

            try
            {
                return ReflectLeased();
            }
            finally
            {
                Release();
            }
        }

        private List<ShokadoGlobal> ReflectLeased()
        {
            var reflection = ShokadoNative.skd_shim_reflect(handle);
            var globals = reflection->Globals;
            var members = reflection->Members;
            var result = new List<ShokadoGlobal>(reflection->GlobalCount);

            for (var i = 0; i < reflection->GlobalCount; i++)
            {
                var global = globals[i];
                var memberNames = new string[global.MemberCount];
                var memberTypes = new string[global.MemberCount];
                var memberOffsets = new int[global.MemberCount];

                for (var m = 0; m < global.MemberCount; m++)
                {
                    var member = members[global.FirstMember + m];
                    memberNames[m] = Marshal.PtrToStringUTF8((nint)member.Name)!;
                    memberTypes[m] = Marshal.PtrToStringUTF8((nint)member.TypeName)!;
                    memberOffsets[m] = (int)member.Offset;
                }

                var name = Marshal.PtrToStringUTF8((nint)global.Name)!;
                result.Add(new ShokadoGlobal(name, (int)global.Binding, (int)global.TypeSize, memberNames, memberTypes, memberOffsets));
            }

            return result;
        }

        private static string ReadAndFree(byte* text)
        {
            var message = text == null ? "Bento compile failed" : Marshal.PtrToStringUTF8((nint)text)!;
            ShokadoNative.skd_shim_free(text);

            return message;
        }

        private void Acquire()
        {
            lock (gate)
            {
                ObjectDisposedException.ThrowIf(retired, this);
                users++;
            }
        }

        private void Release()
        {
            lock (gate)
            {
                users--;
                FreeIfUnused();
            }
        }

        /// <summary>Frees the native module once the calls running on it have finished.</summary>
        public void Dispose()
        {
            lock (gate)
            {
                retired = true;
                FreeIfUnused();
            }
        }

        private void FreeIfUnused()
        {
            if (retired && users == 0 && handle != 0)
            {
                ShokadoNative.skd_shim_module_free(handle);
                handle = 0;
            }
        }
    }
}
