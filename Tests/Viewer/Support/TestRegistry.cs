using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace Tests.Viewer
{
    /// <summary>Registry of Windows in a file, which only this process sees.</summary>
    [SupportedOSPlatform("windows")]
    internal static partial class TestRegistry
    {
        /// <summary>KEY_ALL_ACCESS of Windows.</summary>
        private const int AllAccess = 0xF003F;

        [LibraryImport("advapi32.dll", EntryPoint = "RegLoadAppKeyW", StringMarshalling = StringMarshalling.Utf16)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static partial int RegLoadAppKey(string file, out SafeRegistryHandle key, int access, int options, int reserved);

        /// <summary>Creates the file, which can be deleted once the returned key and all keys below are disposed.</summary>
        /// <returns>Key that stands for HKEY_CURRENT_USER.</returns>
        public static RegistryKey Create(string path)
        {
#pragma warning disable CA2000 // The returned key disposes the handle
            var error = RegLoadAppKey(path, out var key, AllAccess, options: 0, reserved: 0);
#pragma warning restore CA2000

            if (error != 0)
            {
                throw new Win32Exception(error);
            }

            return RegistryKey.FromHandle(key);
        }

        /// <summary>Lists the values of a key and of all keys below, and the keys without any, one on each line.</summary>
        public static string Describe(RegistryKey key)
        {
            List<string> lines = [];
            AddLines(key, "", lines);
            return string.Join('\n', lines);
        }

        private static void AddLines(RegistryKey key, string path, List<string> lines)
        {
            foreach (var name in key.GetValueNames().Order(StringComparer.Ordinal))
            {
                var value = key.GetValue(name);
                var text = value is byte[] bytes ? Convert.ToHexString(bytes) : value;
                lines.Add($@"{path}\{name} {key.GetValueKind(name)} {text}".TrimEnd());
            }

            if (key.ValueCount == 0 && key.SubKeyCount == 0)
            {
                lines.Add(path);
            }

            foreach (var name in key.GetSubKeyNames().Order(StringComparer.Ordinal))
            {
                using var child = key.OpenSubKey(name)!;
                AddLines(child, Path.Join(path, name), lines);
            }
        }
    }
}
