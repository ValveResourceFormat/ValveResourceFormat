using System.IO;
using System.Threading.Tasks;
using TUnit.Assertions.Enums;
using ValveResourceFormat.CompiledShader;
using ValveResourceFormat.Compression;

namespace Tests.Compression
{
    public class Z3DecoderTest
    {
        public static IEnumerable<string> FramesWithExpectedOutput()
        {
            foreach (var file in TestFixtures.FilesIn("Z3", "*.z3.bin"))
            {
                var name = file[..^".z3.bin".Length];

                if (!name.StartsWith("dict_", StringComparison.Ordinal) && File.Exists(TestFixtures.Path("Z3", name + ".raw.bin")))
                {
                    yield return name;
                }
            }
        }

        [Test]
        [MethodDataSource(nameof(FramesWithExpectedOutput))]
        public async Task DecodesFrame(string name)
        {
            var frame = await File.ReadAllBytesAsync(TestFixtures.Path("Z3", name + ".z3.bin"));
            var expected = await File.ReadAllBytesAsync(TestFixtures.Path("Z3", name + ".raw.bin"));
            var output = new byte[expected.Length];

            var written = Z3Decoder.Decompress(frame, output);

            await Assert.That(written).IsEqualTo(expected.Length);
            await Assert.That(output).IsEquivalentTo(expected, EqualityComparer<byte>.Default, CollectionOrdering.Matching);
        }

        [Test]
        public async Task DecodesMultiBlockFrameWithCrossBlockMatches()
        {
            var frame = await File.ReadAllBytesAsync(TestFixtures.Path("Z3", "big_zero_1m_plus.z3.bin"));
            var output = new byte[1048832];
            output.AsSpan().Fill(0xFF);

            var written = Z3Decoder.Decompress(frame, output);

            await Assert.That(written).IsEqualTo(output.Length);
            await Assert.That(output.AsSpan().IndexOfAnyExcept((byte)0)).IsEqualTo(-1);
        }

        [Test]
        public void CorruptedFramesAreDecodedOrRejected()
        {
            var output = new byte[0x10000];

            foreach (var name in TestFixtures.FilesIn("Z3", "*.z3.bin"))
            {
                if (name.StartsWith("big_zero_1m_plus", StringComparison.Ordinal))
                {
                    continue;
                }

                var frame = File.ReadAllBytes(TestFixtures.Path("Z3", name));

                for (var length = 0; length < frame.Length; length++)
                {
                    TryDecompress(frame.AsSpan(0, length), output);
                }

                for (var bit = 0; bit < 8 * frame.Length; bit++)
                {
                    frame[bit >> 3] ^= (byte)(1 << (bit & 7));
                    TryDecompress(frame, output);
                    frame[bit >> 3] ^= (byte)(1 << (bit & 7));
                }
            }
        }

        private static void TryDecompress(ReadOnlySpan<byte> frame, Span<byte> output)
        {
            try
            {
                Z3Decoder.Decompress(frame, output);
            }
            catch (InvalidDataException)
            {
            }
        }

        [Test]
        public void ThrowsOnTruncatedFrame()
        {
            var frame = File.ReadAllBytes(TestFixtures.Path("Z3", "crafted_mode2.z3.bin"));
            var output = new byte[520];

            Assert.Throws<InvalidDataException>(() => Z3Decoder.Decompress(frame.AsSpan(0, frame.Length / 2), output));
        }

        [Test]
        public void ThrowsWhenContentIsLargerThanOutput()
        {
            var frame = File.ReadAllBytes(TestFixtures.Path("Z3", "crafted_mode2.z3.bin"));
            var output = new byte[519];

            Assert.Throws<InvalidDataException>(() => Z3Decoder.Decompress(frame, output));
        }

        [Test]
        public void ThrowsOnTrailingByte()
        {
            var frame = File.ReadAllBytes(TestFixtures.Path("Z3", "crafted_mode2.z3.bin"));
            var output = new byte[520];

            Assert.Throws<InvalidDataException>(() => Z3Decoder.Decompress([.. frame, 0], output));
        }

        [Test]
        public void ThrowsOnChecksumMismatch()
        {
            var frame = File.ReadAllBytes(TestFixtures.Path("Z3", "stream_tiny_chunks_ck.z3.bin"));
            var output = new byte[375];

            frame[^1] ^= 1;

            Assert.Throws<InvalidDataException>(() => Z3Decoder.Decompress(frame, output));
        }

        public static IEnumerable<string> DictionaryFrames() => ["dict_offset_is_content_length", "dict_run_into_output", "dict_delta_at_start"];

        [Test]
        [MethodDataSource(nameof(DictionaryFrames))]
        public async Task DecodesDictionaryFrame(string name)
        {
            var frame = await File.ReadAllBytesAsync(TestFixtures.Path("Z3", name + ".z3.bin"));
            var expected = await File.ReadAllBytesAsync(TestFixtures.Path("Z3", name + ".raw.bin"));
            var output = new byte[expected.Length];

            var written = Z3Decoder.Decompress(frame, output, Z3ShaderDictionary.GetDictionary_e60c546c());

            await Assert.That(written).IsEqualTo(expected.Length);
            await Assert.That(output).IsEquivalentTo(expected, EqualityComparer<byte>.Default, CollectionOrdering.Matching);
        }

        [Test]
        public void ThrowsOnDictionaryFrameWithoutDictionary()
        {
            var frame = File.ReadAllBytes(TestFixtures.Path("Z3", "dict_delta_at_start.z3.bin"));
            var output = new byte[400];

            Assert.Throws<InvalidDataException>(() => Z3Decoder.Decompress(frame, output));
        }

        [Test]
        public void ThrowsOnDictionaryIdMismatch()
        {
            var frame = File.ReadAllBytes(TestFixtures.Path("Z3", "dict_delta_at_start.z3.bin"));
            var output = new byte[400];
            // Frame byte, then a two byte content size
            var idOffset = 3;

            frame[idOffset] ^= 1;

            Assert.Throws<InvalidDataException>(() => Z3Decoder.Decompress(frame, output, Z3ShaderDictionary.GetDictionary_e60c546c()));
        }

        [Test]
        public void ThrowsOnDictionaryFrameWithPresetBits()
        {
            var frame = File.ReadAllBytes(TestFixtures.Path("Z3", "dict_delta_at_start.z3.bin"));
            var output = new byte[400];

            frame[0] |= 0x40;

            Assert.Throws<InvalidDataException>(() => Z3Decoder.Decompress(frame, output, Z3ShaderDictionary.GetDictionary_e60c546c()));
        }

        [Test]
        public async Task IgnoresDictionaryForFrameWithoutDictionaryId()
        {
            var frame = await File.ReadAllBytesAsync(TestFixtures.Path("Z3", "crafted_mode2.z3.bin"));
            var expected = new byte[520];
            var output = new byte[520];

            Z3Decoder.Decompress(frame, expected);
            Z3Decoder.Decompress(frame, output, Z3ShaderDictionary.GetDictionary_e60c546c());

            await Assert.That(output).IsEquivalentTo(expected, EqualityComparer<byte>.Default, CollectionOrdering.Matching);
        }

        private static byte[] ReadEmbeddedDictionary()
        {
            using var stream = typeof(Z3Dictionary).Assembly.GetManifestResourceStream("ValveResourceFormat.Utils.vfx_z3_e60c546c.bin")!;
            var data = new byte[stream.Length];
            stream.ReadExactly(data);
            return data;
        }

        [Test]
        public void ThrowsOnTruncatedDictionary()
        {
            var data = ReadEmbeddedDictionary();

            Assert.Throws<InvalidDataException>(() => Z3Dictionary.Parse(data[..^1]));
        }

        [Test]
        public void ThrowsOnDictionaryWithoutId()
        {
            var data = ReadEmbeddedDictionary();

            data.AsSpan(4, 4).Clear();

            Assert.Throws<InvalidDataException>(() => Z3Dictionary.Parse(data));
        }
    }
}
