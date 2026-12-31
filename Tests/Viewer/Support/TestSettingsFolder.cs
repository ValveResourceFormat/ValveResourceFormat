using System.IO;
using System.Runtime.CompilerServices;

namespace Tests.Viewer
{
    /// <summary>Settings folder of all tests, created on the first write.</summary>
    public static class TestSettingsFolder
    {
        public static readonly string Folder = Path.Combine(Path.GetTempPath(), $"{nameof(TestSettingsFolder)}-{Environment.ProcessId}");

        // Set before a class of a test can use the app, which reads the variable only once
        [ModuleInitializer]
        internal static void SetVariable() => Environment.SetEnvironmentVariable("S2V_SETTINGS_FOLDER", Folder);
    }
}
