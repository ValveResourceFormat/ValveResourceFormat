using System.Diagnostics;
using System.Reflection;
using System.Threading;
using ValveResourceFormat.Compression;

namespace ValveResourceFormat.CompiledShader
{
    /// <summary>
    /// The z3 dictionaries used by <see cref="VfxStaticComboVcsEntry"/> blocks.
    /// </summary>
    internal static class Z3ShaderDictionary
    {
        private static readonly Lock DictionaryLock = new();
        private static Z3Dictionary? Dictionary_e60c546c;
        private static Z3Dictionary? Dictionary_c832b0cc;

        public static Z3Dictionary GetDictionary_e60c546c()
        {
            lock (DictionaryLock)
            {
                return Dictionary_e60c546c ??= Load("ValveResourceFormat.Utils.vfx_z3_e60c546c.bin");
            }
        }

        public static Z3Dictionary GetDictionary_c832b0cc()
        {
            lock (DictionaryLock)
            {
                return Dictionary_c832b0cc ??= Load("ValveResourceFormat.Utils.vfx_z3_c832b0cc.bin");
            }
        }

        private static Z3Dictionary Load(string resourceName)
        {
            using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resourceName);
            Debug.Assert(stream != null);

            var data = new byte[stream.Length];
            stream.ReadExactly(data);

            return Z3Dictionary.Parse(data);
        }
    }
}
