using System.Diagnostics;
using OpenTK.Graphics.OpenGL;
using ValveResourceFormat.Renderer.Materials;

namespace ValveResourceFormat.Renderer.Buffers;

/// <summary>GLSL sampler types a <see cref="BindlessTable"/> row holds a handle for, named as the GLSL type.</summary>
public enum BindlessSamplerType
{
    /// <summary><c>sampler2D</c>.</summary>
    Sampler2D,
    /// <summary><c>sampler2DArray</c>.</summary>
    Sampler2DArray,
    /// <summary><c>sampler3D</c>.</summary>
    Sampler3D,
    /// <summary><c>samplerCube</c>.</summary>
    SamplerCube,
    /// <summary><c>samplerCubeArray</c>.</summary>
    SamplerCubeArray,
    /// <summary><c>sampler2DMS</c>.</summary>
    Sampler2DMS,
    /// <summary><c>sampler2DShadow</c>.</summary>
    Sampler2DShadow,
    /// <summary><c>sampler2DArrayShadow</c>.</summary>
    Sampler2DArrayShadow,
}

/// <summary>
/// Shader storage buffer of bindless texture handles, one <c>uvec2</c> row per <see cref="TextureBinding"/> in use.
/// </summary>
/// <remarks>
/// Rows start with one row per <see cref="ReservedTextureSlots"/> member, then one default row per
/// <see cref="BindlessSamplerType"/>, then the default normal, mask and error rows, then the rows
/// <see cref="Acquire"/> hands out. A reserved row starts on the default of its declared type.
/// A handle stays resident until the texture object it reads is replaced or deleted.
/// </remarks>
public sealed class BindlessTable
{
    /// <summary>Number of rows in the table.</summary>
    private const int Capacity = 16384;

    private const int SamplerTypeCount = (int)BindlessSamplerType.Sampler2DArrayShadow + 1;

    /// <summary>First default row, followed by one row per <see cref="BindlessSamplerType"/> in order.</summary>
    private const int FirstDefaultRow = (int)ReservedTextureSlots.Last + 1;

    /// <summary>Row of the default normal map.</summary>
    private const int DefaultNormalRow = FirstDefaultRow + SamplerTypeCount;

    /// <summary>Row of the default mask.</summary>
    private const int DefaultMaskRow = DefaultNormalRow + 1;

    /// <summary>Row of the error texture.</summary>
    private const int ErrorRow = DefaultMaskRow + 1;

    /// <summary>First row <see cref="Acquire"/> hands out.</summary>
    private const int FirstAllocatedRow = ErrorRow + 1;

    /// <summary>The binding a row reads and the number of <see cref="Acquire"/> callers sharing it.</summary>
    private struct Row
    {
        public TextureBinding Binding;
        public int References;
    }

    /// <summary>Rows that read a texture, and the handles made resident for its texture objects.</summary>
    internal sealed class TextureRows(BindlessTable table)
    {
        public BindlessTable Table { get; } = table;
        public List<int> Rows { get; } = [];
        public List<ulong> Handles { get; } = [];
    }

    private readonly StorageBuffer buffer;

    /// <summary>Handle in each row, the CPU copy of <see cref="buffer"/>.</summary>
    private readonly ulong[] handles = new ulong[Capacity];
    private readonly Row[] rows = new Row[Capacity];
    private readonly BindlessSamplerType[] reservedTypes = new BindlessSamplerType[FirstDefaultRow];
    private readonly Dictionary<TextureBinding, int> bindingRows = [];
    private readonly Stack<int> freeRows = [];
    private int nextRow = FirstAllocatedRow;

    /// <summary>Textures whose <see cref="RenderTexture.BindlessRows"/> belong to this table.</summary>
    private readonly HashSet<RenderTexture> textures = [];

    /// <summary>First row written since the last <see cref="Upload"/>, <see cref="Capacity"/> when none.</summary>
    private int dirtyStart = Capacity;

    /// <summary>Row after the last one written since the last <see cref="Upload"/>.</summary>
    private int dirtyEnd;

    internal BindlessTable(MaterialLoader materialLoader)
    {
        Point(GetDefaultRow(BindlessSamplerType.Sampler2D), materialLoader.GetDefaultColor());
        Point(GetDefaultRow(BindlessSamplerType.Sampler2DArray), materialLoader.GetDefaultTextureArray());
        Point(GetDefaultRow(BindlessSamplerType.Sampler3D), materialLoader.GetDefaultVolume());
        Point(GetDefaultRow(BindlessSamplerType.SamplerCube), materialLoader.GetDefaultCube());
        Point(GetDefaultRow(BindlessSamplerType.SamplerCubeArray), materialLoader.GetDefaultCubeArray());
        Point(GetDefaultRow(BindlessSamplerType.Sampler2DMS), materialLoader.GetDefaultMultisample());
        Point(GetDefaultRow(BindlessSamplerType.Sampler2DShadow), materialLoader.GetDefaultShadow());
        Point(GetDefaultRow(BindlessSamplerType.Sampler2DArrayShadow), materialLoader.GetDefaultShadowArray());

        // Read with the sampler state of a material texture
        var materialSampler = MaterialLoader.GetMaterialSampler(RsTextureAddressMode.Wrap, RsTextureAddressMode.Wrap);
        Point(DefaultNormalRow, new TextureBinding(materialLoader.GetDefaultNormal(), materialSampler));
        Point(DefaultMaskRow, new TextureBinding(materialLoader.GetDefaultMask(), materialSampler));
        Point(ErrorRow, new TextureBinding(materialLoader.GetErrorTexture(), materialSampler));

        foreach (var (slot, type) in MaterialLoader.ReservedTextureSlotByName.Values)
        {
            reservedTypes[(int)slot] = type;
            handles[(int)slot] = handles[GetDefaultRow(type)];
        }

        buffer = new StorageBuffer(ReservedBufferSlots.BindlessHandles, nameof(ReservedBufferSlots.BindlessHandles));
        buffer.Create(handles, Capacity * sizeof(ulong), BufferUsage.Dynamic);
        buffer.BindBufferBase();

        dirtyStart = Capacity;
        dirtyEnd = 0;
    }

    /// <summary>Gets the row holding the default handle of a sampler type.</summary>
    /// <param name="type">The GLSL sampler type.</param>
    public static int GetDefaultRow(BindlessSamplerType type) => FirstDefaultRow + (int)type;

    /// <summary>Gets the row a sampler reads when its material has no texture for it, picked by name for a <c>sampler2D</c>.</summary>
    /// <param name="samplerName">The sampler uniform name.</param>
    /// <param name="type">The GLSL sampler type.</param>
    public static int GetDefaultRow(string samplerName, BindlessSamplerType type)
    {
        if (type != BindlessSamplerType.Sampler2D)
        {
            return GetDefaultRow(type);
        }

        if (samplerName.Contains("color", StringComparison.OrdinalIgnoreCase))
        {
            return ErrorRow;
        }

        if (samplerName.Contains("normal", StringComparison.OrdinalIgnoreCase))
        {
            return DefaultNormalRow;
        }

        if (samplerName.Contains("mask", StringComparison.OrdinalIgnoreCase))
        {
            return DefaultMaskRow;
        }

        return ErrorRow;
    }

    /// <summary>Returns the row of a binding, shared by every caller of an equal binding, allocating it on first use.</summary>
    /// <param name="binding">The texture view and sampler state read through the row.</param>
    /// <returns>The row index, to pass to <see cref="Release"/> once no longer read.</returns>
    public int Acquire(in TextureBinding binding)
    {
        if (bindingRows.TryGetValue(binding, out var row))
        {
            rows[row].References++;
            return row;
        }

        row = AllocateRow();
        rows[row].References = 1;
        bindingRows.Add(binding, row);
        Point(row, binding);

        return row;
    }

    /// <summary>Drops one reference to a row from <see cref="Acquire"/>, freeing the row when none remain.</summary>
    /// <param name="row">The row index.</param>
    public void Release(int row)
    {
        ref var entry = ref rows[row];

        Debug.Assert(row >= FirstAllocatedRow && entry.References > 0, $"Row {row} was not acquired");

        entry.References--;

        if (entry.References > 0)
        {
            return;
        }

        bindingRows.Remove(entry.Binding);
        entry.Binding.Texture.BindlessRows?.Rows.Remove(row);
        entry.Binding = default;
        freeRows.Push(row);
    }

    /// <summary>Points a reserved row at another binding.</summary>
    /// <param name="slot">The reserved row.</param>
    /// <param name="binding">The texture view and sampler state read through the row from now on.</param>
    public void Rewrite(ReservedTextureSlots slot, in TextureBinding binding)
    {
        var row = (int)slot;
        ref var entry = ref rows[row];

        Debug.Assert(GetSamplerType(binding) == reservedTypes[row], $"Reserved row {slot} holds a {reservedTypes[row]}, not a {GetSamplerType(binding)}");

        if (entry.Binding == binding)
        {
            return;
        }

        // A reserved row holds no binding until its first rewrite
        if (entry.Binding.Texture is { } oldTexture)
        {
            oldTexture.BindlessRows?.Rows.Remove(row);
        }

        Point(row, binding);
    }

    /// <summary>Uploads the rows written since the last upload, before a draw reads the table.</summary>
    internal void Upload()
    {
        if (dirtyEnd <= dirtyStart)
        {
            return;
        }

        buffer.Update<ulong>(handles.AsSpan(dirtyStart, dirtyEnd - dirtyStart), dirtyStart * sizeof(ulong));
        dirtyStart = Capacity;
        dirtyEnd = 0;
    }

    /// <summary>Writes new handles into the rows of a texture whose texture objects changed, then makes the old handles non-resident.</summary>
    /// <param name="texture">The texture, before its old texture objects are deleted.</param>
    internal void Repoint(RenderTexture texture)
    {
        var textureRows = texture.BindlessRows!;
        var oldHandles = textureRows.Handles.ToArray();
        textureRows.Handles.Clear();

        foreach (var row in textureRows.Rows)
        {
            WriteRow(row, MakeResident(textureRows, rows[row].Binding));
        }

        foreach (var handle in oldHandles)
        {
            if (!textureRows.Handles.Contains(handle))
            {
                GL.Arb.MakeTextureHandleNonResident(handle);
            }
        }
    }

    /// <summary>Points the rows of a texture at the default of their type and makes its handles non-resident.</summary>
    /// <remarks>The rows stay owned. Their owners rewrite or release them as usual.</remarks>
    /// <param name="texture">The texture, before it is deleted.</param>
    internal void Forget(RenderTexture texture)
    {
        var textureRows = texture.BindlessRows!;

        foreach (var row in textureRows.Rows)
        {
            WriteRow(row, handles[GetDefaultRow(GetSamplerType(rows[row].Binding))]);
        }

        foreach (var handle in textureRows.Handles)
        {
            GL.Arb.MakeTextureHandleNonResident(handle);
        }

        texture.BindlessRows = null;
        textures.Remove(texture);
    }

    /// <summary>Makes every handle non-resident, then deletes the buffer.</summary>
    internal void Delete()
    {
        foreach (var texture in textures)
        {
            foreach (var handle in texture.BindlessRows!.Handles)
            {
                GL.Arb.MakeTextureHandleNonResident(handle);
            }

            texture.BindlessRows = null;
        }

        textures.Clear();
        buffer.Delete();
    }

    private int AllocateRow()
    {
        if (freeRows.TryPop(out var row))
        {
            return row;
        }

        if (nextRow == Capacity)
        {
            throw new InvalidOperationException($"The bindless texture table is full, all {Capacity} rows are in use.");
        }

        return nextRow++;
    }

    /// <summary>Points a row at a binding and adds it to the rows of the binding's texture.</summary>
    private void Point(int row, in TextureBinding binding)
    {
        var texture = binding.Texture;

        if (texture.BindlessRows == null)
        {
            texture.BindlessRows = new TextureRows(this);
            textures.Add(texture);
        }

        rows[row].Binding = binding;
        texture.BindlessRows.Rows.Add(row);
        WriteRow(row, MakeResident(texture.BindlessRows, binding));
    }

    private void WriteRow(int row, ulong handle)
    {
        handles[row] = handle;
        dirtyStart = Math.Min(dirtyStart, row);
        dirtyEnd = Math.Max(dirtyEnd, row + 1);
    }

    // Equal sampler states can return equal handles, and making a resident handle resident again is an error
    private static ulong MakeResident(TextureRows textureRows, in TextureBinding binding)
    {
        var handle = (ulong)GL.Arb.GetTextureSamplerHandle(binding.ReadHandle, GraphicsDevice.GetSampler(binding.Sampler));

        if (!textureRows.Handles.Contains(handle))
        {
            GL.Arb.MakeTextureHandleResident(handle);
            textureRows.Handles.Add(handle);
        }

        return handle;
    }

    /// <summary>Gets the sampler type that reads a binding.</summary>
    internal static BindlessSamplerType GetSamplerType(in TextureBinding binding)
    {
        var shadow = binding.Sampler.CompareFunction != null;

        return binding.Texture.Target switch
        {
            TextureTarget.Texture2D when shadow => BindlessSamplerType.Sampler2DShadow,
            TextureTarget.Texture2D => BindlessSamplerType.Sampler2D,
            TextureTarget.Texture2DArray when shadow => BindlessSamplerType.Sampler2DArrayShadow,
            TextureTarget.Texture2DArray => BindlessSamplerType.Sampler2DArray,
            TextureTarget.Texture3D => BindlessSamplerType.Sampler3D,
            TextureTarget.TextureCubeMap => BindlessSamplerType.SamplerCube,
            TextureTarget.TextureCubeMapArray => BindlessSamplerType.SamplerCubeArray,
            TextureTarget.Texture2DMultisample => BindlessSamplerType.Sampler2DMS,
            _ => throw new NotSupportedException($"{binding.Texture.Target} textures have no bindless sampler type."),
        };
    }

    /// <summary>Gets the sampler type of a GLSL sampler type name, such as <c>sampler2DArray</c>.</summary>
    /// <param name="glslName">The GLSL type name.</param>
    /// <param name="type">The sampler type, when the name has one.</param>
    /// <returns><see langword="true"/> when the table holds handles of the GLSL type.</returns>
    internal static bool TryGetSamplerType(string glslName, out BindlessSamplerType type)
        => Enum.TryParse(glslName, ignoreCase: true, out type);
}

/// <summary>A <see cref="BindlessTable"/> row held by one owner, swapped for the row of each new binding.</summary>
internal struct BindlessRowLease
{
    private TextureBinding binding;

    /// <summary>The held row, 0 when none is held since row 0 is reserved.</summary>
    private int row;

    /// <summary>Holds the row of a binding, releasing the row held before when the binding changed.</summary>
    /// <returns>The row of <paramref name="newBinding"/>.</returns>
    public int Set(BindlessTable table, in TextureBinding newBinding)
    {
        if (row != 0 && binding == newBinding)
        {
            return row;
        }

        Release(table);
        row = table.Acquire(newBinding);
        binding = newBinding;

        return row;
    }

    /// <summary>Releases the held row, if any.</summary>
    public void Release(BindlessTable table)
    {
        if (row == 0)
        {
            return;
        }

        table.Release(row);
        row = 0;
        binding = default;
    }
}
