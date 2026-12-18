using System.Diagnostics;
using System.IO;
using ValveKeyValue;
using ValveResourceFormat.Compression;
using ValveResourceFormat.ResourceTypes;

namespace ValveResourceFormat.CompiledShader;

/// <summary>
/// Directory entry for a static combo, holding what is needed to locate and lazily unserialize it.
/// </summary>
public class VfxStaticComboVcsEntry
{
    private const int LZMA_MAGIC = 0x414D5A4C;

    /// <summary>Gets the parent program data.</summary>
    public required VfxProgramData ParentProgramData { get; init; }
    /// <summary>Gets the static combo identifier.</summary>
    public long StaticComboId { get; init; }
    /// <summary>Gets the file offset.</summary>
    public int FileOffset { get; init; }

    /// <summary>
    /// Resource entry for KeyValues-based files.
    /// </summary>
    public record ResourceEntry(KVObject ComboData, VfxShaderAttribute[] AllAttributes, IReadOnlyList<KVObject> ByteCodeDescArray);

    /// <summary>Gets the entry data of KeyValues-based files.</summary>
    public ResourceEntry? ResourceData { get; init; }

    /// <summary>
    /// Unserializes the static combo data.
    /// </summary>
    public VfxStaticComboData Unserialize() => Unserialize(readBytecode: true);

    /// <summary>
    /// Unserializes the static combo data. Without <paramref name="readBytecode"/>, the shader files are left
    /// with empty bytecode, for callers that only need the rest of the combo.
    /// </summary>
    internal VfxStaticComboData Unserialize(bool readBytecode)
    {
        if (ResourceData is not null)
        {
            return new VfxStaticComboData(
                ResourceData.ComboData,
                StaticComboId,
                ResourceData.AllAttributes,
                ResourceData.ByteCodeDescArray,
                ParentProgramData,
                readBytecode
            );
        }

        // CVfxStaticComboData::Unserialize
        using var pooledStream = OpenUncompressedData();
        return new VfxStaticComboData(pooledStream, StaticComboId, ParentProgramData, readBytecode);
    }

    private PooledMemoryStream OpenUncompressedData()
    {
        // Same lock as the static combo cache, as the data reader is shared
        lock (ParentProgramData)
        {
            var dataReader = ParentProgramData.DataReader;
            Debug.Assert(dataReader != null);

            dataReader.BaseStream.Position = FileOffset;

            var pooledStream = GetUncompressedStaticComboDataStream(dataReader);
            pooledStream.Position = 0;
            return pooledStream;
        }
    }

    /// <summary>
    /// Unserializes only the attributes of the static combo, without reading its shader files or dynamic combo data.
    /// </summary>
    internal VfxShaderAttribute[] UnserializeAttributes()
    {
        if (ResourceData is not null)
        {
            return VfxStaticComboData.GetAttributes(ResourceData.ComboData, ResourceData.AllAttributes);
        }

        using var pooledStream = OpenUncompressedData();
        return VfxStaticComboData.ReadAttributes(pooledStream, ParentProgramData);
    }

    internal static PooledMemoryStream GetUncompressedStaticComboDataStream(BinaryReader reader)
    {
        var compressionTypeOrSize = reader.ReadInt32();

        // Older files prefix each block with its size, followed by an LZMA stream, or by the raw body
        // for features. Whether a given version uses this framing differs between engine builds.
        if (compressionTypeOrSize >= 0)
        {
            if (reader.ReadInt32() != LZMA_MAGIC)
            {
                reader.BaseStream.Position -= 4;

                var uncompressedStream = new PooledMemoryStream(compressionTypeOrSize);
                reader.BaseStream.ReadExactly(uncompressedStream.BufferSpan);
                return uncompressedStream;
            }

            var lzmaUncompressedSize = reader.ReadInt32();
            var lzmaCompressedSize = reader.ReadInt32();

            var outStream = new PooledMemoryStream(lzmaUncompressedSize);
            LzmaDecoder.Decode(reader.BaseStream, lzmaCompressedSize, outStream.BufferSpan);
            return outStream;
        }

        var compressionType = -compressionTypeOrSize;
        var uncompressedSize = reader.ReadInt32();
        var compressedSize = reader.ReadInt32();

        var stream = new PooledMemoryStream(uncompressedSize);

        switch (compressionType)
        {
            case 1: // Uncompressed
                if (compressedSize != uncompressedSize)
                {
                    throw new InvalidDataException($"Uncompressed static combo block has {compressedSize} bytes, expected {uncompressedSize}");
                }

                reader.BaseStream.ReadExactly(stream.BufferSpan);
                break;

            case 2: // ZStd without dictionary
            case 3: // ZStd with dictionary 1
            case 5: // ZStd with dictionary 2
            {
                var dictionary = compressionType switch
                {
                    3 => ZstdDictionary.GetDictionary_2bc2fa87(),
                    5 => ZstdDictionary.GetDictionary_255df362(),
                    _ => null,
                };

                BinaryKV3.DecompressZSTD(reader, stream.BufferSpan, compressedSize, dictionary);
                break;
            }

            case 4: // Raw LZ4 block, not an LZ4 frame
                BinaryKV3.DecompressLZ4(reader, stream.BufferSpan, compressedSize);
                break;

            case 6: // Z3 with dictionary 1
            case 7: // Z3 with dictionary 2
            {
                var dictionary = compressionType switch
                {
                    6 => Z3ShaderDictionary.GetDictionary_e60c546c(),
                    _ => Z3ShaderDictionary.GetDictionary_c832b0cc(),
                };

                BinaryKV3.DecompressZ3(reader, stream.BufferSpan, compressedSize, dictionary);
                break;
            }

            default:
                throw new UnexpectedMagicException("Unknown compression", compressionType);
        }

        return stream;
    }
}
