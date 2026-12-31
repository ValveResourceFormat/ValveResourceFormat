using System.Collections;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using ValveResourceFormat.App.Configuration;

namespace Tests.Viewer
{
    public class SettingsFileTest
    {
        private static string CreateFile(string settings) => $"\"ValveResourceFormat\"\n{{\n{settings}\n}}\n";

        [Test]
        public async Task ReadsAndWritesEveryKey()
        {
            const string Text = """
                "ValveResourceFormat"
                {
                	"GameSearchPaths"
                	{
                		"0"	"C:\games\csgo\gameinfo.gi"
                		"1"	"D:\folder\"
                	}
                	"OpenDirectory"	"C:\open"
                	"SaveDirectory"	"C:\save"
                	"BookmarkedFiles"
                	{
                		"0"	"vpk:steam:730/game/csgo/pak01_dir.vpk:models/a%25b.vmdl_c"
                	}
                	"RecentFiles"
                	{
                		"0"	"C:\oldest.vpk"
                		"1"	"C:\newest.vpk"
                	}
                	"SavedCameras"
                	{
                		"Saved Camera #1"
                		{
                			"0"	"1"
                			"1"	"-2.5"
                			"2"	"3"
                			"3"	"-0.25"
                			"4"	"1.5"
                		}
                	}
                	"Theme"	"2"
                	"MaxTextureSize"	"1024"
                	"ShadowResolution"	"512"
                	"HorizontalFieldOfView"	"75.17818"
                	"ViewmodelFieldOfView"	"70"
                	"MouseSensitivity"	"2.5"
                	"SmoothCameraEnabled"	"0"
                	"SmoothTransitions"	"0"
                	"AntiAliasingSamples"	"4"
                	"WindowTop"	"-10"
                	"WindowLeft"	"20"
                	"WindowWidth"	"1280"
                	"WindowHeight"	"800"
                	"WindowState"	"2"
                	"Volume"	"0.25"
                	"Vsync"	"0"
                	"DisplayFps"	"0"
                	"QuickFilePreview"	"3"
                	"OpenExplorerOnStart"	"0"
                	"TextViewerFontSize"	"12"
                	"PackageGridView"	"0"
                	"PackageGridSize"	"4"
                	"_VERSION_DO_NOT_MODIFY"	"17"
                	"Update"
                	{
                		"CheckAutomatically"	"0"
                		"Channel"	"1"
                		"NextCheck"	"2026-12-27T10:00:00"
                		"Version"	"21.2.0+549c8410691e3cc44a6cd6258bbba7170b1e25bf"
                		"LatestDevBuild"	"7125"
                		"LatestStableVersion"	"20.0"
                	}
                }

                """;

            var config = SettingsFile.Read(Text);

            using var stream = new MemoryStream();
            SettingsFile.Write(stream, config);
            var written = Encoding.UTF8.GetString(stream.ToArray());

            // Each value differs from the default, so a key that is not read is written with another value
            await Assert.That(written).IsEqualTo(Text.ReplaceLineEndings("\n"));

            // A setting that is missing in Read, or in the text above, still has the default
            string[] unread = [.. FindDefaults(config, new AppConfig()), .. FindDefaults(config.Update, new AppUpdateState())];
            await Assert.That(unread).IsEmpty();
        }

        /// <summary>Finds the properties that have the default value or no elements.</summary>
        private static IEnumerable<string> FindDefaults<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>(T settings, T defaults)
        {
            foreach (var property in typeof(T).GetProperties())
            {
                var value = property.GetValue(settings);

                if (Equals(value, property.GetValue(defaults)) || value is ICollection { Count: 0 })
                {
                    yield return property.Name;
                }
            }
        }

        [Test]
        [Arguments("")]
        [Arguments("\"KeyOfANewerVersion\" \"1\" \"ObjectOfANewerVersion\" { \"Theme\" \"2\" } \"Update\" { \"Unknown\" \"1\" }")]
        public async Task MissingKeysKeepTheirDefaults(string settings)
        {
            var config = SettingsFile.Read(CreateFile(settings));

            // The empty lists are the same objects, and a dictionary is only equal to itself
            var defaults = new AppConfig { SavedCameras = config.SavedCameras };

            await Assert.That(config).IsEqualTo(defaults);
            await Assert.That(config.SavedCameras).IsEmpty();
        }

        [Test]
        [Arguments("\"windowtop\" \"-3\"", -3)]
        [Arguments("\"WindowTop\" \"1\" \"WindowTop\" \"7\"", 7)]
        [Arguments("\"WindowTop\" \"16.6\"", 17)]
        [Arguments("\"WindowTop\" \"16.5\"", 16)]
        public async Task WholeNumbersAreRounded(string settings, int expected)
        {
            var config = SettingsFile.Read(CreateFile(settings));

            await Assert.That(config.WindowTop).IsEqualTo(expected);
        }

        // Older builds write a vertical angle below version 16, and lose the horizontal one when they save
        [Test]
        [Arguments("\"FieldOfView\" \"60\"", 75.17818f)]
        [Arguments("\"FieldOfView\" \"60\" \"_VERSION_DO_NOT_MODIFY\" \"15\"", 75.17818f)]
        [Arguments("\"FieldOfView\" \"60\" \"_VERSION_DO_NOT_MODIFY\" \"16\"", 60)]
        [Arguments("\"FieldOfView\" \"60\" \"HorizontalFieldOfView\" \"100\" \"_VERSION_DO_NOT_MODIFY\" \"17\"", 60)]
        [Arguments("\"HorizontalFieldOfView\" \"100\" \"_VERSION_DO_NOT_MODIFY\" \"15\"", 100)]
        [Arguments("\"FieldOfView\" \"0\" \"_VERSION_DO_NOT_MODIFY\" \"15\"", 106.2602f)]
        public async Task FieldOfViewOfOlderBuildsIsConverted(string settings, float expected)
        {
            var config = SettingsFile.Read(CreateFile(settings));

            await Assert.That(config.FieldOfView).IsEqualTo(expected).Within(0.0001f);
        }

        [Test]
        public async Task NumbersInTextsAreNotRewritten()
        {
            var config = SettingsFile.Read(CreateFile("""
                "OpenDirectory" "007"
                "SaveDirectory" ""
                "RecentFiles" { "1" "1e5" "0" "21.10" }
                """));

            await Assert.That(config.OpenDirectory).IsEqualTo("007");
            await Assert.That(config.SaveDirectory).IsEqualTo("");
            await Assert.That(string.Join('|', config.RecentFiles)).IsEqualTo("21.10|1e5");
        }
    }
}
