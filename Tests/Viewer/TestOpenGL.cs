using System.Collections.Concurrent;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace Tests.Viewer
{
    /// <summary>Functions of OpenGL that draw nothing, and answer as if everything worked.</summary>
    internal static unsafe class TestOpenGL
    {
        private const int MajorVersion = 0x821B;
        private const int MinorVersion = 0x821C;
        private const int ExtensionCount = 0x821D;
        private const int LinkStatus = 0x8B82;
        private const int ActiveUniforms = 0x8B86;
        private const int ActiveUniformMaxLength = 0x8B87;
        private const int Sampler2D = 0x8B5E;
        private const int FramebufferComplete = 0x8CD5;
        private const int AlreadySignaled = 0x911A;
        private const int TimeoutExpired = 0x911B;
        private const int UpperLeft = 0x8CA2;
        private const int DebugSourceApi = 0x8246;
        private const int DebugTypeError = 0x824C;
        private const int DebugSeverityHigh = 0x9146;

        private static ReadOnlySpan<byte> PictureUniform => "g_tPicture"u8;

        private static readonly nint Text = Marshal.StringToCoTaskMemUTF8("Test");
        private static int lastObject;

        /// <summary>Textures that were not deleted, with their size.</summary>
        private static readonly ConcurrentDictionary<int, Size> Textures = [];

        /// <summary>Rectangles that were drawn with one call.</summary>
        /// <param name="Texture">The texture that was bound last, or 0 when that was deleted.</param>
        /// <param name="First">Index of the first rectangle.</param>
        /// <param name="Count">How many rectangles there were.</param>
        public readonly record struct RectDraw(int Texture, int First, int Count);

        [ThreadStatic]
        private static List<RectDraw>? rectDraws;

        /// <summary>List that gets the rectangles that the calling thread draws, or null while no test reads them.</summary>
        public static List<RectDraw>? RectDraws
        {
            get => rectDraws;
            set => rectDraws = value;
        }

        [ThreadStatic]
        private static int boundTexture;

        [ThreadStatic]
        private static int lastCopyTarget;

        [ThreadStatic]
        private static nint debugCallback;

        [ThreadStatic]
        private static bool isTopRowFirst;

        /// <summary>Whether the context of the calling thread was set up to have the top row first.</summary>
        public static bool IsTopRowFirst => isTopRowFirst;

        [ThreadStatic]
        private static int timestampCount;

        /// <summary>How many timestamps the calling thread has asked the GPU for.</summary>
        public static int TimestampCount => timestampCount;

        /// <summary>Fences that were not deleted, with the thread that made each one, or 0 once that has flushed it.</summary>
        private static readonly Dictionary<nint, int> Fences = [];
        private static readonly Lock FencesLock = new();
        private static int unflushedWaits;

        public static int FenceCount
        {
            get
            {
                lock (FencesLock)
                {
                    return Fences.Count;
                }
            }
        }

        /// <summary>How often a thread waited for a fence that another one had not flushed, which may last forever.</summary>
        public static int UnflushedWaits => unflushedWaits;

        [ThreadStatic]
        private static int busyLooks;

        /// <summary>How often the GPU is still busy when the calling thread asks for a fence.</summary>
        public static int BusyLooks
        {
            get => busyLooks;
            set => busyLooks = value;
        }

        /// <summary>The texture that the last copy of the calling thread changed.</summary>
        public static int LastCopyTarget => lastCopyTarget;

        /// <summary>Forgets the state of the context that was current on the calling thread before.</summary>
        public static void StartContext()
        {
            debugCallback = 0;
            isTopRowFirst = false;
            boundTexture = 0;
        }

        /// <summary>Reports an error as the driver does. Nobody hears of it when the context has no callback.</summary>
        public static void SendError(string message)
        {
            if (debugCallback == 0)
            {
                return;
            }

            var text = Marshal.StringToCoTaskMemUTF8(message);
            ((delegate* unmanaged<int, int, int, int, int, nint, nint, void>)debugCallback)(DebugSourceApi, DebugTypeError, 0, DebugSeverityHigh, message.Length, text, 0);
            Marshal.FreeCoTaskMem(text);
        }

        /// <summary>Whether a texture was made and not deleted.</summary>
        public static bool Exists(int texture) => Textures.ContainsKey(texture);

        /// <summary>How many textures of this size were made and not deleted.</summary>
        public static int CountTextures(Size size) => Textures.Values.Count(textureSize => textureSize == size);

        public static nint GetFunction(string name) => name switch
        {
            "glGetIntegerv" => (nint)(delegate* unmanaged<int, int*, void>)&GetInteger,
            "glGetString" or "glGetStringi" => (nint)(delegate* unmanaged<nint>)&GetText,
            "glGetProgramiv" => (nint)(delegate* unmanaged<int, int, int*, void>)&GetProgram,
            "glCheckFramebufferStatus" => (nint)(delegate* unmanaged<int>)&CheckFramebufferStatus,
            "glCreateProgram" or "glCreateShader" => (nint)(delegate* unmanaged<int>)&CreateObject,
            "glGetActiveUniform" => (nint)(delegate* unmanaged<int, int, int, int*, int*, int*, byte*, void>)&GetActiveUniform,
            "glBindTextureUnit" => (nint)(delegate* unmanaged<int, int, void>)&BindTexture,
            "glDrawArraysInstancedBaseInstance" => (nint)(delegate* unmanaged<int, int, int, int, int, void>)&DrawRects,
            "glCreateFramebuffers" or "glCreateVertexArrays" or "glCreateBuffers" => (nint)(delegate* unmanaged<int, int*, void>)&CreateObjects,
            "glCreateQueries" => (nint)(delegate* unmanaged<int, int, int*, void>)&CreateQueries,
            "glQueryCounter" => (nint)(delegate* unmanaged<int, int, void>)&CountTimestamp,
            "glDebugMessageCallback" => (nint)(delegate* unmanaged<nint, nint, void>)&SetDebugCallback,
            "glClipControl" => (nint)(delegate* unmanaged<int, int, void>)&SetClipControl,
            "glCreateTextures" => (nint)(delegate* unmanaged<int, int, int*, void>)&CreateTextures,
            "glTextureStorage2D" => (nint)(delegate* unmanaged<int, int, int, int, int, void>)&SetTextureSize,
            "glDeleteTextures" => (nint)(delegate* unmanaged<int, int*, void>)&DeleteTextures,
            "glCopyImageSubData" => (nint)(delegate* unmanaged<int, int, int, int, int, int, int, int, int, int, int, int, int, int, int, void>)&CopyTexture,
            "glFenceSync" => (nint)(delegate* unmanaged<int, int, nint>)&CreateFence,
            "glFlush" => (nint)(delegate* unmanaged<void>)&Flush,
            "glClientWaitSync" => (nint)(delegate* unmanaged<nint, int, ulong, int>)&WaitForFence,
            "glDeleteSync" => (nint)(delegate* unmanaged<nint, void>)&DeleteFence,

            // The caller cleans up the arguments, so one function fits all others
            _ => (nint)(delegate* unmanaged<int>)&DoNothing,
        };

        [UnmanagedCallersOnly]
        private static int DoNothing() => 0;

        [UnmanagedCallersOnly]
        private static void GetInteger(int name, int* value) => *value = name switch
        {
            MajorVersion => 4,
            MinorVersion => 6,
            ExtensionCount => 0,

            // A limit, such as that of texture units
            _ => 32,
        };

        [UnmanagedCallersOnly]
        private static nint GetText() => Text;

        [UnmanagedCallersOnly]
        private static void GetProgram(int program, int name, int* value) => *value = name switch
        {
            LinkStatus or ActiveUniforms => 1,
            ActiveUniformMaxLength => PictureUniform.Length + 1,
            _ => 0,
        };

        /// <summary>Every program has the texture of the shader that draws the UI.</summary>
        [UnmanagedCallersOnly]
        private static void GetActiveUniform(int program, int index, int bufferSize, int* length, int* size, int* type, byte* name)
        {
            PictureUniform.CopyTo(new Span<byte>(name, bufferSize));
            name[PictureUniform.Length] = 0;
            *length = PictureUniform.Length;
            *size = 1;
            *type = Sampler2D;
        }

        [UnmanagedCallersOnly]
        private static void BindTexture(int unit, int texture) => boundTexture = texture;

        [UnmanagedCallersOnly]
        private static void DrawRects(int mode, int firstVertex, int vertexCount, int count, int first)
            => rectDraws?.Add(new RectDraw(Textures.ContainsKey(boundTexture) ? boundTexture : 0, first, count));

        [UnmanagedCallersOnly]
        private static int CheckFramebufferStatus() => FramebufferComplete;

        [UnmanagedCallersOnly]
        private static int CreateObject() => Interlocked.Increment(ref lastObject);

        [UnmanagedCallersOnly]
        private static void CreateObjects(int count, int* objects) => FillObjects(count, objects);

        [UnmanagedCallersOnly]
        private static void CreateQueries(int target, int count, int* objects) => FillObjects(count, objects);

        [UnmanagedCallersOnly]
        private static void CountTimestamp(int query, int target) => timestampCount++;

        [UnmanagedCallersOnly]
        private static void SetDebugCallback(nint callback, nint parameter) => debugCallback = callback;

        [UnmanagedCallersOnly]
        private static void SetClipControl(int origin, int depth) => isTopRowFirst = origin == UpperLeft;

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
            => lastCopyTarget = target;

        [UnmanagedCallersOnly]
        private static nint CreateFence(int condition, int flags)
        {
            var fence = Interlocked.Increment(ref lastObject);

            lock (FencesLock)
            {
                Fences.Add(fence, Environment.CurrentManagedThreadId);
            }

            return fence;
        }

        [UnmanagedCallersOnly]
        private static void Flush()
        {
            lock (FencesLock)
            {
                foreach (var (fence, thread) in Fences)
                {
                    if (thread == Environment.CurrentManagedThreadId)
                    {
                        Fences[fence] = 0;
                    }
                }
            }
        }

        [UnmanagedCallersOnly]
        private static int WaitForFence(nint fence, int flags, ulong timeout)
        {
            lock (FencesLock)
            {
                var thread = Fences[fence];

                if (thread != 0 && thread != Environment.CurrentManagedThreadId)
                {
                    unflushedWaits++;
                }
            }

            if (busyLooks > 0)
            {
                busyLooks--;
                return TimeoutExpired;
            }

            return AlreadySignaled;
        }

        [UnmanagedCallersOnly]
        private static void DeleteFence(nint fence)
        {
            lock (FencesLock)
            {
                Fences.Remove(fence);
            }
        }

        private static void FillObjects(int count, int* objects)
        {
            for (var i = 0; i < count; i++)
            {
                objects[i] = Interlocked.Increment(ref lastObject);
            }
        }
    }
}
