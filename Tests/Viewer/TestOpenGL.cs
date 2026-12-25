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
        private const int FramebufferComplete = 0x8CD5;

        private static readonly nint Text = Marshal.StringToCoTaskMemUTF8("Test");
        private static int lastObject;

        public static nint GetFunction(string name) => name switch
        {
            "glGetIntegerv" => (nint)(delegate* unmanaged<int, int*, void>)&GetInteger,
            "glGetString" or "glGetStringi" => (nint)(delegate* unmanaged<nint>)&GetText,
            "glGetProgramiv" => (nint)(delegate* unmanaged<int, int, int*, void>)&GetProgram,
            "glCheckFramebufferStatus" => (nint)(delegate* unmanaged<int>)&CheckFramebufferStatus,
            "glCreateProgram" or "glCreateShader" => (nint)(delegate* unmanaged<int>)&CreateObject,
            "glCreateFramebuffers" or "glCreateVertexArrays" => (nint)(delegate* unmanaged<int, int*, void>)&CreateObjects,
            "glCreateTextures" => (nint)(delegate* unmanaged<int, int, int*, void>)&CreateTextures,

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
        private static void GetProgram(int program, int name, int* value) => *value = name == LinkStatus ? 1 : 0;

        [UnmanagedCallersOnly]
        private static int CheckFramebufferStatus() => FramebufferComplete;

        [UnmanagedCallersOnly]
        private static int CreateObject() => Interlocked.Increment(ref lastObject);

        [UnmanagedCallersOnly]
        private static void CreateObjects(int count, int* objects) => FillObjects(count, objects);

        [UnmanagedCallersOnly]
        private static void CreateTextures(int target, int count, int* objects) => FillObjects(count, objects);

        private static void FillObjects(int count, int* objects)
        {
            for (var i = 0; i < count; i++)
            {
                objects[i] = Interlocked.Increment(ref lastObject);
            }
        }
    }
}
