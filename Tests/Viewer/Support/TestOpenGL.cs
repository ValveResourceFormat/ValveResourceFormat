using System.Collections.Concurrent;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using OpenTK.Graphics.OpenGL;

namespace Tests.Viewer
{
    /// <summary>Fake OpenGL functions that draw nothing and always report success.</summary>
    internal static unsafe class TestOpenGL
    {
        private static ReadOnlySpan<byte> PictureUniform => "g_tPicture"u8;

        private static readonly nint Text = Marshal.StringToCoTaskMemUTF8("Test");
        private static int LastObject;

        /// <summary>Size of each texture that was not deleted.</summary>
        private static readonly ConcurrentDictionary<int, Size> Textures = [];

        [ThreadStatic]
        private static int BoundTexture;

        /// <summary>
        /// List that collects the bound texture of each draw call of the calling thread, or 0 for a deleted one.
        /// Null to collect none.
        /// </summary>
        [field: ThreadStatic]
        public static List<int>? DrawnTextures { get; set; }

        /// <summary>Fences created on the calling thread, minus the deleted ones.</summary>
        [field: ThreadStatic]
        public static int FenceCount { get; private set; }

        /// <summary>Target texture of the last copy on the calling thread.</summary>
        [field: ThreadStatic]
        public static int LastCopyTarget { get; private set; }

        /// <summary>Resets the context state of the calling thread.</summary>
        public static void StartContext() => BoundTexture = 0;

        /// <summary>Whether a texture was created and not deleted.</summary>
        public static bool Exists(int texture) => Textures.ContainsKey(texture);

        /// <summary>Counts the textures of the given size that were created and not deleted.</summary>
        public static int CountTextures(Size size) => Textures.Values.Count(textureSize => textureSize == size);

        public static nint GetFunction(string name) => name switch
        {
            "glGetIntegerv" => (nint)(delegate* unmanaged<GetPName, int*, void>)&GetInteger,
            "glGetString" or "glGetStringi" => (nint)(delegate* unmanaged<nint>)&GetText,
            "glGetProgramiv" => (nint)(delegate* unmanaged<int, GetProgramParameterName, int*, void>)&GetProgram,
            "glCheckFramebufferStatus" => (nint)(delegate* unmanaged<FramebufferStatus>)&CheckFramebufferStatus,
            "glCreateProgram" or "glCreateShader" => (nint)(delegate* unmanaged<int>)&CreateObject,
            "glGetActiveUniform" => (nint)(delegate* unmanaged<int, int, int, int*, int*, ActiveUniformType*, byte*, void>)&GetActiveUniform,
            "glBindTextureUnit" => (nint)(delegate* unmanaged<int, int, void>)&BindTexture,
            "glDrawArraysInstancedBaseInstance" => (nint)(delegate* unmanaged<int, int, int, int, int, void>)&DrawRects,
            "glCreateFramebuffers" or "glCreateVertexArrays" or "glCreateBuffers" => (nint)(delegate* unmanaged<int, int*, void>)&CreateObjects,
            "glCreateQueries" => (nint)(delegate* unmanaged<int, int, int*, void>)&CreateQueries,
            "glCreateTextures" => (nint)(delegate* unmanaged<int, int, int*, void>)&CreateTextures,
            "glTextureStorage2D" => (nint)(delegate* unmanaged<int, int, int, int, int, void>)&SetTextureSize,
            "glDeleteTextures" => (nint)(delegate* unmanaged<int, int*, void>)&DeleteTextures,
            "glCopyImageSubData" => (nint)(delegate* unmanaged<int, int, int, int, int, int, int, int, int, int, int, int, int, int, int, void>)&CopyTexture,
            "glFenceSync" => (nint)(delegate* unmanaged<int, int, nint>)&CreateFence,
            "glClientWaitSync" => (nint)(delegate* unmanaged<nint, int, ulong, WaitSyncStatus>)&WaitForFence,
            "glDeleteSync" => (nint)(delegate* unmanaged<nint, void>)&DeleteFence,

            // The caller cleans up the arguments, so one function fits all others
            _ => (nint)(delegate* unmanaged<int>)&DoNothing,
        };

        [UnmanagedCallersOnly]
        private static int DoNothing() => 0;

        [UnmanagedCallersOnly]
        private static void GetInteger(GetPName name, int* value) => *value = name switch
        {
            GetPName.MajorVersion => 4,
            GetPName.MinorVersion => 6,
            GetPName.NumExtensions => 0,

            // A limit, such as the number of texture units
            _ => 32,
        };

        [UnmanagedCallersOnly]
        private static nint GetText() => Text;

        [UnmanagedCallersOnly]
        private static void GetProgram(int program, GetProgramParameterName name, int* value) => *value = name switch
        {
            GetProgramParameterName.LinkStatus or GetProgramParameterName.ActiveUniforms => 1,
            GetProgramParameterName.ActiveUniformMaxLength => PictureUniform.Length + 1,
            _ => 0,
        };

        /// <summary>Reports the sampler of the UI shader for every program.</summary>
        [UnmanagedCallersOnly]
        private static void GetActiveUniform(int program, int index, int bufferSize, int* length, int* size, ActiveUniformType* type, byte* name)
        {
            PictureUniform.CopyTo(new Span<byte>(name, bufferSize));
            name[PictureUniform.Length] = 0;
            *length = PictureUniform.Length;
            *size = 1;
            *type = ActiveUniformType.Sampler2D;
        }

        [UnmanagedCallersOnly]
        private static void BindTexture(int unit, int texture) => BoundTexture = texture;

        [UnmanagedCallersOnly]
        private static void DrawRects(int mode, int firstVertex, int vertexCount, int count, int first)
        {
            var texture = Exists(BoundTexture) ? BoundTexture : 0;
            DrawnTextures?.Add(texture);
        }

        [UnmanagedCallersOnly]
        private static FramebufferStatus CheckFramebufferStatus() => FramebufferStatus.FramebufferComplete;

        [UnmanagedCallersOnly]
        private static int CreateObject() => Interlocked.Increment(ref LastObject);

        [UnmanagedCallersOnly]
        private static void CreateObjects(int count, int* objects) => FillObjects(count, objects);

        [UnmanagedCallersOnly]
        private static void CreateQueries(int target, int count, int* objects) => FillObjects(count, objects);

        [UnmanagedCallersOnly]
        private static void CreateTextures(int target, int count, int* objects)
        {
            FillObjects(count, objects);

            for (var i = 0; i < count; i++)
            {
                Textures[objects[i]] = Size.Empty;
            }
        }

        [UnmanagedCallersOnly]
        private static void SetTextureSize(int texture, int levels, int format, int width, int height) => Textures[texture] = new Size(width, height);

        [UnmanagedCallersOnly]
        private static void DeleteTextures(int count, int* objects)
        {
            for (var i = 0; i < count; i++)
            {
                Textures.TryRemove(objects[i], out _);
            }
        }

        [UnmanagedCallersOnly]
        private static void CopyTexture(int source, int sourceKind, int sourceLevel, int sourceX, int sourceY, int sourceZ,
            int target, int targetKind, int targetLevel, int targetX, int targetY, int targetZ, int width, int height, int depth)
            => LastCopyTarget = target;

        [UnmanagedCallersOnly]
        private static nint CreateFence(int condition, int flags)
        {
            FenceCount++;
            return Interlocked.Increment(ref LastObject);
        }

        [UnmanagedCallersOnly]
        private static WaitSyncStatus WaitForFence(nint fence, int flags, ulong timeout) => WaitSyncStatus.AlreadySignaled;

        [UnmanagedCallersOnly]
        private static void DeleteFence(nint fence)
        {
            // OpenGL ignores a fence of 0
            if (fence != 0)
            {
                FenceCount--;
            }
        }

        private static void FillObjects(int count, int* objects)
        {
            for (var i = 0; i < count; i++)
            {
                objects[i] = Interlocked.Increment(ref LastObject);
            }
        }
    }
}
