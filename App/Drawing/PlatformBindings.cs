using OpenTK;
using ValveResourceFormat.App.Platform;

namespace ValveResourceFormat.App.Drawing;

/// <summary>OpenGL function loader for OpenTK.</summary>
internal sealed class PlatformBindings(IPlatform platform) : IBindingsContext
{
    public nint GetProcAddress(string procName) => platform.GetGLFunction(procName);
}
