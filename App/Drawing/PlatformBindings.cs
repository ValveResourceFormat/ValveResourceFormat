using OpenTK;
using Source2Viewer.Platform;

namespace Source2Viewer.Drawing;

/// <summary>Gives OpenTK the functions of OpenGL.</summary>
internal sealed class PlatformBindings(IPlatform platform) : IBindingsContext
{
    public nint GetProcAddress(string procName) => platform.GetGLFunction(procName);
}
