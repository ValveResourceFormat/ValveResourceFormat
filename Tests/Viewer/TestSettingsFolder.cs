using System.IO;

namespace Tests.Viewer
{
    /// <summary>The settings folder of all tests. It is created when something writes into it.</summary>
    public static class TestSettingsFolder
    {
        public static readonly string Folder = Path.Combine(Path.GetTempPath(), $"{nameof(TestSettingsFolder)}-{Environment.ProcessId}");

        // The app reads the variable once, so it is set before any test
        [Before(HookType.TestSession)]
        public static void SetVariable() => Environment.SetEnvironmentVariable("S2V_SETTINGS_FOLDER", Folder);
    }
}
