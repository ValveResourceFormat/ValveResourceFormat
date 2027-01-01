using ValveResourceFormat.ResourceTypes;
using ValveResourceFormat.Serialization.KeyValues;

namespace ValveResourceFormat.App.FileTypes;

/// <summary>Names the blocks of a model after the embedded meshes that use them.</summary>
internal static class MeshBlockNames
{
    /// <summary>Keys of a mesh with the index of a block, in older and newer files.</summary>
    private static readonly string[] BlockKeys =
    [
        "data_block", "vbib_block", "morph_block", "tools_vb_block",
        "m_nDataBlock", "m_nMorphBlock", "m_nVBIBBlock", "m_nToolsVBBlock",
    ];

    /// <summary>Keys of a mesh with a list of buffers, which have a block each.</summary>
    private static readonly string[] BufferKeys = ["m_vertexBuffers", "m_indexBuffers", "m_toolsBuffers"];

    /// <summary>Reads the names from the <c>CTRL</c> block. The first mesh counts when several use the same block.</summary>
    /// <returns>Name of the mesh by index of the block. Empty for a file without embedded meshes.</returns>
    public static Dictionary<int, string> Read(ValveResourceFormat.Resource file)
    {
        var names = new Dictionary<int, string>();

        if (file.GetBlockByType(BlockType.CTRL) is not BinaryKV3 control || control.Data.Root.GetArray("embedded_meshes") is not { } meshes)
        {
            return names;
        }

        foreach (var mesh in meshes)
        {
            var name = mesh.GetStringProperty("m_Name") ?? mesh.GetStringProperty("name", string.Empty);

            foreach (var key in BlockKeys)
            {
                AddName(mesh.GetIntegerProperty(key, -1), name);
            }

            foreach (var key in BufferKeys)
            {
                foreach (var buffer in mesh.GetArray(key) ?? [])
                {
                    AddName(buffer.GetIntegerProperty("m_nBlockIndex", -1), name);
                }
            }
        }

        return names;

        void AddName(long blockIndex, string name)
        {
            if (blockIndex >= 0)
            {
                names.TryAdd((int)blockIndex, name);
            }
        }
    }
}
