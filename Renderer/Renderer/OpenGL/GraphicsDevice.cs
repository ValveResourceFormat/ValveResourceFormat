using System.Diagnostics;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;
using OpenTK.Graphics.OpenGL;

namespace ValveResourceFormat.Renderer;

/// <summary>
/// Creates the GPU objects that one or more <see cref="GraphicsContext"/> record against, and keeps a
/// record of them until they are deleted.
/// </summary>
public sealed class GraphicsDevice
{
    internal static GraphicsDevice Current => GraphicsContext.Current.Device;

    private readonly Dictionary<SamplerState, int> samplers = [];

    // Objects not deleted yet, to catch a second delete of the same handle
    private readonly HashSet<(ObjectLabelIdentifier Type, int Handle)> objects = [];

    internal VertexArray.DeviceState VertexArrays { get; } = new();

    /// <summary>
    /// Creates a device. Called once per set of GPU objects that can be used with each other.
    /// </summary>
    /// <returns>The new device, with no contexts yet.</returns>
    public static GraphicsDevice Create()
    {
        return new GraphicsDevice();
    }

    /// <summary>
    /// Creates a context that records against this device's objects.
    /// </summary>
    /// <param name="surface">The window side of the context, opened along with it.</param>
    /// <returns>The new context, not yet current on any thread.</returns>
    public GraphicsContext CreateContext(IGraphicsSurface surface)
    {
        return new GraphicsContext(this, surface);
    }

    /// <summary>
    /// Creates a context for a surface whose currency the caller owns, such as a window made
    /// current once and never released.
    /// </summary>
    /// <returns>The new context, not yet current on any thread.</returns>
    public GraphicsContext CreateContext()
    {
        return new GraphicsContext(this, surface: null);
    }

    /// <summary>Creates a buffer object.</summary>
    public static int CreateBuffer(string name) => Current.CreateBufferCore(name);

    /// <summary>Creates a buffer object holding a copy of the given data.</summary>
    /// <typeparam name="T">Element type of the data.</typeparam>
    /// <param name="name">Debug label, visible in graphics debuggers.</param>
    /// <param name="data">Contents to upload.</param>
    /// <param name="usage">Who writes the buffer and who reads it.</param>
    /// <returns>The buffer handle.</returns>
    public static int CreateBuffer<T>(string name, ReadOnlySpan<T> data, BufferUsage usage) where T : unmanaged
        => Current.CreateBufferCore(name, data, usage);

    /// <summary>Creates a texture object of the given target, without storage.</summary>
    public static int CreateTexture(TextureTarget target, string name) => Current.CreateTextureCore(target, name);

    /// <summary>Creates a texture view over a subrange of another texture's storage.</summary>
    public static int CreateTextureView(int texture, TextureTarget target, ImageFormat format, int minLevel, int numLevels, int minLayer, int numLayers, string name)
        => Current.CreateTextureViewCore(texture, target, format, minLevel, numLevels, minLayer, numLayers, name);

    /// <summary>Gets the sampler object of a sampler state, created on first use and kept until <see cref="DeleteSamplers"/>.</summary>
    public static int GetSampler(in SamplerState state) => Current.GetSamplerCore(state);

    /// <summary>Creates a framebuffer object without attachments.</summary>
    public static int CreateFramebuffer(string name) => Current.CreateFramebufferCore(name);

    /// <summary>Creates a vertex array object without attributes.</summary>
    public static int CreateVertexArray(string name) => Current.CreateVertexArrayCore(name);

    /// <summary>Creates a query object of the given target.</summary>
    public static int CreateQuery(QueryTarget target, string name) => Current.CreateQueryCore(target, name);

    /// <summary>Creates an empty shader object for one stage.</summary>
    public static int CreateShader(ShaderProgramType stage, string name) => Current.CreateShaderCore(stage, name);

    /// <summary>Creates an empty program object.</summary>
    public static int CreateProgram(string name) => Current.CreateProgramCore(name);

    /// <summary>
    /// Deletes a buffer object. Like the other delete methods it does nothing for handle 0, or without a
    /// current context, because a lost context took its objects along.
    /// </summary>
    public static void DeleteBuffer(int handle) => Delete(ObjectLabelIdentifier.Buffer, handle);

    /// <summary>Deletes a texture object or a texture view.</summary>
    public static void DeleteTexture(int handle) => Delete(ObjectLabelIdentifier.Texture, handle);

    /// <summary>Deletes a framebuffer object, without its attachments.</summary>
    public static void DeleteFramebuffer(int handle) => Delete(ObjectLabelIdentifier.Framebuffer, handle);

    /// <summary>Deletes a vertex array object.</summary>
    public static void DeleteVertexArray(int handle) => Delete(ObjectLabelIdentifier.VertexArray, handle);

    /// <summary>Deletes a query object.</summary>
    public static void DeleteQuery(int handle) => Delete(ObjectLabelIdentifier.Query, handle);

    /// <summary>Deletes a shader object.</summary>
    public static void DeleteShader(int handle) => Delete(ObjectLabelIdentifier.Shader, handle);

    /// <summary>Deletes a program object.</summary>
    public static void DeleteProgram(int handle) => Delete(ObjectLabelIdentifier.Program, handle);

    private static void Delete(ObjectLabelIdentifier type, int handle) => GraphicsContext.CurrentOrNull?.Device.DeleteCore(type, handle);

    private void DeleteCore(ObjectLabelIdentifier type, int handle)
    {
        if (!objects.Remove((type, handle)))
        {
            Debug.Assert(handle == 0, $"{type} {handle} is already deleted or belongs to another device");
            return;
        }

        switch (type)
        {
            case ObjectLabelIdentifier.Buffer: GL.DeleteBuffer(handle); break;
            case ObjectLabelIdentifier.Texture: GL.DeleteTexture(handle); break;
            case ObjectLabelIdentifier.Framebuffer: GL.DeleteFramebuffer(handle); break;
            case ObjectLabelIdentifier.VertexArray:
                GL.DeleteVertexArray(handle);
                VertexArrays.Forget(handle);
                break;
            case ObjectLabelIdentifier.Query: GL.DeleteQuery(handle); break;
            case ObjectLabelIdentifier.Shader: GL.DeleteShader(handle); break;
            case ObjectLabelIdentifier.Program: GL.DeleteProgram(handle); break;
            case ObjectLabelIdentifier.Sampler: GL.DeleteSampler(handle); break;
        }
    }

    private void Register(ObjectLabelIdentifier type, int handle, string name)
    {
        objects.Add((type, handle));
        Label(type, handle, name);
    }

    private int CreateBufferCore(string name)
    {
        GL.CreateBuffers(1, out int handle);
        Register(ObjectLabelIdentifier.Buffer, handle, name);
        return handle;
    }

    private int CreateBufferCore<T>(string name, ReadOnlySpan<T> data, BufferUsage usage) where T : unmanaged
    {
        var handle = CreateBufferCore(name);
        var size = data.Length * Unsafe.SizeOf<T>();
        ref var bytes = ref Unsafe.As<T, byte>(ref MemoryMarshal.GetReference(data));

        // Static contents are never written again, so they use immutable storage.
        // Immutable storage cannot be zero sized, so an empty buffer stays mutable.
        if (usage == BufferUsage.Static && size > 0)
        {
            GL.NamedBufferStorage(handle, size, ref bytes, BufferStorageFlags.None);
        }
        else
        {
            GL.NamedBufferData(handle, size, ref bytes, usage.ToGLBufferUsageHint());
        }

        return handle;
    }

    private int CreateTextureCore(TextureTarget target, string name)
    {
        GL.CreateTextures(target, 1, out int handle);
        Register(ObjectLabelIdentifier.Texture, handle, name);
        return handle;
    }

    private int CreateTextureViewCore(int texture, TextureTarget target, ImageFormat format, int minLevel, int numLevels, int minLayer, int numLayers, string name)
    {
        // A view needs a name without a target yet, which only the non-DSA path hands out.
        var handle = GL.GenTexture();
        GL.TextureView(handle, target, texture, (PixelInternalFormat)format.ToGLSizedInternalFormat(), minLevel, numLevels, minLayer, numLayers);
        Register(ObjectLabelIdentifier.Texture, handle, name);
        return handle;
    }

    private int GetSamplerCore(in SamplerState state)
    {
        if (samplers.TryGetValue(state, out var handle))
        {
            return handle;
        }

        GL.CreateSamplers(1, out handle);
        Register(ObjectLabelIdentifier.Sampler, handle, state.ToString());
        state.ApplyTo(handle);

        samplers.Add(state, handle);
        return handle;
    }

    /// <summary>Deletes the sampler objects <see cref="GetSampler"/> created.</summary>
    internal void DeleteSamplers()
    {
        foreach (var handle in samplers.Values)
        {
            Delete(ObjectLabelIdentifier.Sampler, handle);
        }

        samplers.Clear();
    }

    /// <summary>
    /// Deletes every object that nobody has deleted yet. A context that shares its objects with others does not
    /// take them along.
    /// </summary>
    internal void DeleteRemainingObjects(ILogger logger)
    {
        // The objects are gone together with their context
        if (GraphicsContext.CurrentOrNull == null)
        {
            return;
        }

#if DEBUG
        foreach (var (type, count) in objects.CountBy(static item => item.Type))
        {
            logger.LogDebug("Deleting {Count} objects of type {Type} that nobody has deleted", count, type);
        }
#endif

        foreach (var (type, handle) in objects.ToArray())
        {
            Delete(type, handle);
        }
    }

    private int CreateFramebufferCore(string name)
    {
        GL.CreateFramebuffers(1, out int handle);
        Register(ObjectLabelIdentifier.Framebuffer, handle, name);
        return handle;
    }

    private int CreateVertexArrayCore(string name)
    {
        GL.CreateVertexArrays(1, out int handle);
        Register(ObjectLabelIdentifier.VertexArray, handle, name);
        return handle;
    }

    private int CreateQueryCore(QueryTarget target, string name)
    {
        GL.CreateQueries(target, 1, out int handle);
        Register(ObjectLabelIdentifier.Query, handle, name);
        return handle;
    }

    private int CreateShaderCore(ShaderProgramType stage, string name)
    {
        var handle = GL.CreateShader(stage.ToGLShaderType());
        Register(ObjectLabelIdentifier.Shader, handle, name);
        return handle;
    }

    private int CreateProgramCore(string name)
    {
        var handle = GL.CreateProgram();
        Register(ObjectLabelIdentifier.Program, handle, name);
        return handle;
    }

    [Conditional("DEBUG")]
    private static void Label(ObjectLabelIdentifier identifier, int handle, string name)
    {
#if DEBUG
        if (name.Length == 0)
        {
            return;
        }

        var maxLength = GLEnvironment.MaxLabelLength;
        var length = maxLength > 0 ? Math.Min(maxLength, name.Length) : name.Length;

        GL.ObjectLabel(identifier, handle, length, name);
#endif
    }
}
