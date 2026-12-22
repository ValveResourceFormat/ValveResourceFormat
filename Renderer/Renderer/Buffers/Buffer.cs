using OpenTK.Graphics.OpenGL;

namespace ValveResourceFormat.Renderer.Buffers
{
    /// <summary>
    /// Base class for OpenGL buffer objects with automatic binding management.
    /// </summary>
    public abstract class Buffer
    {
        /// <summary>Gets the OpenGL buffer target type.</summary>
        public BufferTarget Target { get; }
        /// <summary>Gets the OpenGL buffer object handle.</summary>
        public int Handle { get; private set; }
        /// <summary>Gets the shader binding point index.</summary>
        public int BindingPoint { get; }
        /// <summary>Gets the debug name for this buffer.</summary>
        public string Name { get; }

        /// <summary>Gets or sets the current size of the buffer in bytes.</summary>
        public virtual int Size { get; set; }

        private readonly BufferRangeTarget bindTarget;

        /// <summary>Initializes a new buffer with the given target, binding point, and debug name.</summary>
        protected Buffer(BufferTarget target, int bindingPoint, string name)
        {
            Target = target;
            bindTarget = (BufferRangeTarget)target;
            Handle = GraphicsDevice.CreateBuffer(name);
            BindingPoint = bindingPoint;
            Name = name;
        }

        /// <summary>Binds this buffer to its binding point using <c>glBindBufferBase</c>.</summary>
        public void BindBufferBase()
        {
            GL.BindBufferBase(bindTarget, BindingPoint, Handle);
        }

        /// <summary>Binds this buffer to a binding point other than its own. Binding one buffer to several
        /// points at once is allowed; all of the blocks reading it are declared <c>readonly</c>.</summary>
        /// <param name="bindingPoint">The slot to bind to instead of <see cref="BindingPoint"/>.</param>
        public void BindBufferBase(ReservedBufferSlots bindingPoint)
        {
            GL.BindBufferBase(bindTarget, (int)bindingPoint, Handle);
        }

        /// <summary>Replaces the buffer object.</summary>
        protected void RecreateHandle()
        {
            GraphicsDevice.DeleteBuffer(Handle);
            Handle = GraphicsDevice.CreateBuffer(Name);
        }

        /// <summary>Deletes the underlying OpenGL buffer object.</summary>
        public virtual void Delete()
        {
            GraphicsDevice.DeleteBuffer(Handle);
        }
    }
}
