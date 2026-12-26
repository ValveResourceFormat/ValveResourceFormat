using System.IO;

namespace Tests.Viewer
{
    /// <summary>Settings folder of all tests, created on the first write.</summary>
    public static class TestSettingsFolder
    {
        public static readonly string Folder = Path.Combine(Path.GetTempPath(), $"{nameof(TestSettingsFolder)}-{Environment.ProcessId}");

        // Set before any test, because the app reads the variable only once
        [Before(HookType.TestSession)]
        public static void SetVariable() => Environment.SetEnvironmentVariable("S2V_SETTINGS_FOLDER", Folder);
    }
}
