using OpenTK;
using Source2Viewer.Platform;

namespace Source2Viewer.Drawing;

/// <summary>OpenGL function loader for OpenTK.</summary>
internal sealed class PlatformBindings(IPlatform platform) : IBindingsContext
{
    public nint GetProcAddress(string procName) => platform.GetGLFunction(procName);
}
