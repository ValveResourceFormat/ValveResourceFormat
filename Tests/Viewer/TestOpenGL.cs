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

        [ThreadStatic]
        private static nint DebugCallback;

        /// <summary>Creating thread of each fence that was not deleted, or 0 once the thread has flushed.</summary>
        private static readonly Dictionary<nint, int> Fences = [];
        private static readonly Lock FencesLock = new();

        /// <summary>Instanced draw call for rectangles.</summary>
        /// <param name="Texture">Last bound texture, or 0 for a deleted one.</param>
        /// <param name="First">Index of the first rectangle.</param>
        /// <param name="Count">Number of rectangles.</param>
        public readonly record struct RectDraw(int Texture, int First, int Count);

        /// <summary>List that collects the draw calls of the calling thread, or null to collect none.</summary>
        [field: ThreadStatic]
        public static List<RectDraw>? RectDraws { get; set; }

        /// <summary>Upload of pixels into a part of a texture.</summary>
        /// <param name="TextureSize">Size of the whole texture.</param>
        /// <param name="Place">Part of the texture.</param>
        public readonly record struct TextureUpload(Size TextureSize, Rectangle Place);

        /// <summary>List that collects the texture uploads of the calling thread, or null to collect none.</summary>
        [field: ThreadStatic]
        public static List<TextureUpload>? TextureUploads { get; set; }

        /// <summary>Whether the context of the calling thread has the clip origin at the upper left.</summary>
        [field: ThreadStatic]
        public static bool IsTopRowFirst { get; private set; }

        /// <summary>Number of timestamp queries of the calling thread.</summary>
        [field: ThreadStatic]
        public static int TimestampCount { get; private set; }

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

        /// <summary>Number of waits for an unflushed fence of another thread, which may never end with a real driver.</summary>
        public static int UnflushedWaits { get; private set; }

        /// <summary>Number of fence polls of the calling thread that still report a busy GPU.</summary>
        [field: ThreadStatic]
        public static int BusyPolls { get; set; }

        /// <summary>Target texture of the last copy on the calling thread.</summary>
        [field: ThreadStatic]
        public static int LastCopyTarget { get; private set; }

        /// <summary>Resets the context state of the calling thread.</summary>
        public static void StartContext()
        {
            DebugCallback = 0;
            IsTopRowFirst = false;
            BoundTexture = 0;
        }

        /// <summary>Reports a driver error to the debug callback of the current context, if there is one.</summary>
        public static void SendError(string message)
        {
            if (DebugCallback == 0)
            {
                return;
            }

            var callback = (delegate* unmanaged<DebugSource, DebugType, int, DebugSeverity, int, nint, nint, void>)DebugCallback;
            var text = Marshal.StringToCoTaskMemUTF8(message);
            callback(DebugSource.DebugSourceApi, DebugType.DebugTypeError, 0, DebugSeverity.DebugSeverityHigh, message.Length, text, 0);
            Marshal.FreeCoTaskMem(text);
        }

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
            "glQueryCounter" => (nint)(delegate* unmanaged<int, int, void>)&CountTimestamp,
            "glDebugMessageCallback" => (nint)(delegate* unmanaged<nint, nint, void>)&SetDebugCallback,
            "glClipControl" => (nint)(delegate* unmanaged<ClipOrigin, int, void>)&SetClipControl,
            "glCreateTextures" => (nint)(delegate* unmanaged<int, int, int*, void>)&CreateTextures,
            "glTextureStorage2D" => (nint)(delegate* unmanaged<int, int, int, int, int, void>)&SetTextureSize,
            "glTextureSubImage2D" => (nint)(delegate* unmanaged<int, int, int, int, int, int, int, int, nint, void>)&UploadPixels,
            "glDeleteTextures" => (nint)(delegate* unmanaged<int, int*, void>)&DeleteTextures,
            "glCopyImageSubData" => (nint)(delegate* unmanaged<int, int, int, int, int, int, int, int, int, int, int, int, int, int, int, void>)&CopyTexture,
            "glFenceSync" => (nint)(delegate* unmanaged<int, int, nint>)&CreateFence,
            "glFlush" => (nint)(delegate* unmanaged<void>)&Flush,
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
            var texture = Textures.ContainsKey(BoundTexture) ? BoundTexture : 0;
            RectDraws?.Add(new RectDraw(texture, first, count));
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
        private static void CountTimestamp(int query, int target) => TimestampCount++;

        [UnmanagedCallersOnly]
        private static void SetDebugCallback(nint callback, nint parameter) => DebugCallback = callback;

        [UnmanagedCallersOnly]
        private static void SetClipControl(ClipOrigin origin, int depth) => IsTopRowFirst = origin == ClipOrigin.UpperLeft;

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
        private static void UploadPixels(int texture, int level, int x, int y, int width, int height, int format, int type, nint pixels)
            => TextureUploads?.Add(new TextureUpload(Textures[texture], new Rectangle(x, y, width, height)));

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
            var fence = Interlocked.Increment(ref LastObject);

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
        private static WaitSyncStatus WaitForFence(nint fence, int flags, ulong timeout)
        {
            lock (FencesLock)
            {
                var thread = Fences[fence];

                if (thread != 0 && thread != Environment.CurrentManagedThreadId)
                {
                    UnflushedWaits++;
                }
            }

            if (BusyPolls > 0)
            {
                BusyPolls--;
                return WaitSyncStatus.TimeoutExpired;
            }

            return WaitSyncStatus.AlreadySignaled;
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
                objects[i] = Interlocked.Increment(ref LastObject);
            }
        }
    }
}
