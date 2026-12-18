using System.Buffers.Binary;
using System.IO;

namespace ValveResourceFormat.Compression
{
    /// <summary>
    /// A set of entropy tables with optional history that precedes the frame content, used for the built-in preset sets and for dictionary files.
    /// </summary>
    /// <remarks>
    /// File: "Z3D2", a u32 id, then per table a presence byte and 256 code lengths, then a u32 content length and the content.
    /// The content length must be a multiple of 4 and the file must end with the content.
    /// </remarks>
    internal sealed class Z3Dictionary
    {
        private const int RecordSize = 1 + Z3Decoder.PresetTableSize;
        private const int ContentLengthOffset = 8 + (Z3Decoder.PresetTablesPerSet * RecordSize);
        private const int HeaderSize = ContentLengthOffset + 4;

        /// <summary>Gets the dictionary id that frames refer to, 0 for a built-in set.</summary>
        public uint Id { get; }

        /// <summary>Gets the history bytes.</summary>
        public ReadOnlyMemory<byte> Content { get; }

        /// <summary>Gets the lookup tables by slot, empty for a slot without a table.</summary>
        public ushort[][] Lookups { get; }

        /// <summary>Gets one bit per slot that has a table.</summary>
        public int SlotMask { get; }

        /// <summary>
        /// Builds the lookups of the tables marked in <paramref name="slotMask"/>.
        /// </summary>
        /// <param name="id">The dictionary id.</param>
        /// <param name="content">The history bytes.</param>
        /// <param name="lengths">The code lengths of every slot, 256 bytes each.</param>
        /// <param name="slotMask">One bit per slot that has a table.</param>
        /// <exception cref="InvalidDataException">A table is not a complete code.</exception>
        public Z3Dictionary(uint id, ReadOnlyMemory<byte> content, ReadOnlySpan<byte> lengths, int slotMask)
        {
            Id = id;
            Content = content;
            Lookups = Z3Decoder.BuildTableLookups(lengths, slotMask);
            SlotMask = slotMask;
        }

        /// <summary>
        /// Parses and validates a dictionary file.
        /// </summary>
        /// <param name="data">The complete file, kept as the history.</param>
        /// <exception cref="InvalidDataException">The file is malformed.</exception>
        public static Z3Dictionary Parse(byte[] data)
        {
            if (data.Length < HeaderSize || !data.AsSpan(0, 4).SequenceEqual("Z3D2"u8))
            {
                throw new InvalidDataException("z3 dictionary has a bad header.");
            }

            var id = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(4));

            if (id == 0)
            {
                throw new InvalidDataException("z3 dictionary has no id.");
            }

            var contentLength = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(ContentLengthOffset));

            if (contentLength % 4 != 0 || data.Length - HeaderSize != contentLength)
            {
                throw new InvalidDataException("z3 dictionary content length is invalid.");
            }

            Span<byte> lengths = stackalloc byte[Z3Decoder.PresetTablesPerSet * Z3Decoder.PresetTableSize];
            var slotMask = 0;

            for (var table = 0; table < Z3Decoder.PresetTablesPerSet; table++)
            {
                var record = data.AsSpan(8 + (table * RecordSize), RecordSize);

                if (record[0] != 0)
                {
                    slotMask |= 1 << table;
                }

                record[1..].CopyTo(lengths[(table * Z3Decoder.PresetTableSize)..]);
            }

            return new Z3Dictionary(id, data.AsMemory(HeaderSize), lengths, slotMask);
        }
    }
}
