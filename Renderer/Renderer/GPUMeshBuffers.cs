using ValveResourceFormat.Blocks;

namespace ValveResourceFormat.Renderer
{
    /// <summary>
    /// GPU vertex and index buffers created from <see cref="VBIB"/> mesh data.
    /// </summary>
    public class GPUMeshBuffers
    {
        /// <summary>Gets the OpenGL handles for each uploaded vertex buffer.</summary>
        public int[] VertexBuffers { get; private set; }

        /// <summary>Gets the OpenGL handles for each uploaded index buffer.</summary>
        public int[] IndexBuffers { get; private set; }

        /// <summary>Gets the VBIB of the uploaded buffers.</summary>
        public VBIB Layout { get; }

        /// <summary>Uploads all vertex and index buffers from the provided <see cref="VBIB"/> to the GPU.</summary>
        /// <param name="vbib">Source vertex and index buffer data.</param>
        /// <param name="name">Mesh name used to label the buffers.</param>
        public GPUMeshBuffers(VBIB vbib, string name)
        {
            // Holds only the buffer layouts, so the source resource can be freed once uploaded
            Layout = new VBIB { Resource = null! };
            VertexBuffers = new int[vbib.VertexBuffers.Count];

            for (var i = 0; i < vbib.VertexBuffers.Count; i++)
            {
                var buffer = vbib.VertexBuffers[i];
                VertexBuffers[i] = GraphicsDevice.CreateBuffer($"{name} VB {i}", buffer.Data.AsSpan(0, (int)buffer.TotalSizeInBytes), BufferUsage.Static);
                Layout.VertexBuffers.Add(buffer with { Data = [] });
            }

            IndexBuffers = new int[vbib.IndexBuffers.Count];

            for (var i = 0; i < vbib.IndexBuffers.Count; i++)
            {
                var buffer = vbib.IndexBuffers[i];
                IndexBuffers[i] = GraphicsDevice.CreateBuffer($"{name} IB {i}", buffer.Data.AsSpan(0, (int)buffer.TotalSizeInBytes), BufferUsage.Static);
                Layout.IndexBuffers.Add(buffer with { Data = [] });
            }
        }

        /// <summary>Deletes all GPU vertex and index buffers.</summary>
        public void Delete()
        {
            foreach (var buffer in VertexBuffers)
            {
                GraphicsDevice.DeleteBuffer(buffer);
            }

            foreach (var buffer in IndexBuffers)
            {
                GraphicsDevice.DeleteBuffer(buffer);
            }
        }
    }
}
