using System.Diagnostics;
using Microsoft.Extensions.Logging;
using OpenTK.Graphics.OpenGL;
using ValveResourceFormat.Renderer;
using ValveResourceFormat.UI.Base;

namespace ValveResourceFormat.App.Drawing;

/// <summary>Debug message logging and default render state of an OpenGL context.</summary>
internal static class GLContextSetup
{
    private static readonly DebugProc OpenGLDebugMessageDelegate = OnDebugMessage;

    /// <summary>Sets up the context that is current on the calling thread.</summary>
    public static void Initialize(ILogger logger)
    {
        GL.Enable(EnableCap.DebugOutput);
        GL.DebugMessageCallback(OpenGLDebugMessageDelegate, IntPtr.Zero);

#if DEBUG
        GL.Enable(EnableCap.DebugOutputSynchronous);

        // Filter out performance warnings
        GL.DebugMessageControl(DebugSourceControl.DebugSourceApi, DebugTypeControl.DebugTypeOther, DebugSeverityControl.DebugSeverityNotification, 0, Array.Empty<int>(), false);

        // Filter out debug group push/pops
        GL.DebugMessageControl(DebugSourceControl.DebugSourceApplication, DebugTypeControl.DontCare, DebugSeverityControl.DebugSeverityNotification, 0, Array.Empty<int>(), false);
#else
        // Only log high severity messages in release builds
        GL.DebugMessageControl(DebugSourceControl.DontCare, DebugTypeControl.DontCare, DebugSeverityControl.DontCare, 0, Array.Empty<int>(), false);
        GL.DebugMessageControl(DebugSourceControl.DontCare, DebugTypeControl.DontCare, DebugSeverityControl.DebugSeverityHigh, 0, Array.Empty<int>(), true);
#endif

        GLEnvironment.Initialize(logger);
        GLEnvironment.SetDefaultRenderState();
    }

    private static void OnDebugMessage(DebugSource source, DebugType type, int id, DebugSeverity severity, int length, IntPtr pMessage, IntPtr pUserParam)
    {
        // An exception escaping a native callback would crash the process
        try
        {
            var severityStr = severity.ToString().Replace("DebugSeverity", string.Empty, StringComparison.Ordinal);
            var sourceStr = source.ToString().Replace("DebugSource", string.Empty, StringComparison.Ordinal);
            var typeStr = type.ToString().Replace("DebugType", string.Empty, StringComparison.Ordinal);
            var message = System.Runtime.InteropServices.Marshal.PtrToStringUTF8(pMessage, length);
            var error = $"[{severityStr} {sourceStr} {typeStr}] {message}";

            switch (type)
            {
                case DebugType.DebugTypeError: Log.Error("OpenGL", error); break;
                default: Log.Debug("OpenGL", error); break;
            }
        }
        catch (Exception e)
        {
            Log.Error(nameof(GLContextSetup), $"Failed to log a message of the driver: {e}");
        }

#if DEBUG
        // Without a debugger to catch it, breaking would stop the viewer at a system dialog
        if (type == DebugType.DebugTypeError && source != DebugSource.DebugSourceShaderCompiler && Debugger.IsAttached)
        {
            Debugger.Break();
        }
#endif
    }
}
