using System.Linq;
using System.Threading.Tasks;
using ValveResourceFormat.App.Configuration;

namespace Tests.Viewer
{
    public class SettingsFileTest
    {
        private static string CreateFile(string settings) => $"\"ValveResourceFormat\"\n{{\n{settings}\n}}\n";

        [Test]
        public async Task ReadsEveryKey()
        {
            var config = SettingsFile.Read("""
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
                """);

            using (Assert.Multiple())
            {
                await Assert.That(string.Join('|', config.GameSearchPaths)).IsEqualTo(@"C:\games\csgo\gameinfo.gi|D:\folder\");
                await Assert.That(config.OpenDirectory).IsEqualTo(@"C:\open");
                await Assert.That(config.SaveDirectory).IsEqualTo(@"C:\save");
                await Assert.That(string.Join('|', config.BookmarkedFiles)).IsEqualTo("vpk:steam:730/game/csgo/pak01_dir.vpk:models/a%25b.vmdl_c");
                await Assert.That(string.Join('|', config.RecentFiles)).IsEqualTo(@"C:\oldest.vpk|C:\newest.vpk");
                await Assert.That(config.SavedCameras.Single().Key).IsEqualTo("Saved Camera #1");
                await Assert.That(config.SavedCameras.Single().Value.SequenceEqual([1, -2.5f, 3, -0.25f, 1.5f])).IsTrue();
                await Assert.That(config.Theme).IsEqualTo(2);
                await Assert.That(config.MaxTextureSize).IsEqualTo(1024);
                await Assert.That(config.ShadowResolution).IsEqualTo(512);
                await Assert.That(config.FieldOfView).IsEqualTo(75.17818f);
                await Assert.That(config.ViewmodelFieldOfView).IsEqualTo(70);
                await Assert.That(config.MouseSensitivity).IsEqualTo(2.5f);
                await Assert.That(config.SmoothCameraEnabled).IsFalse();
                await Assert.That(config.SmoothTransitions).IsFalse();
                await Assert.That(config.AntiAliasingSamples).IsEqualTo(4);
                await Assert.That(config.WindowTop).IsEqualTo(-10);
                await Assert.That(config.WindowLeft).IsEqualTo(20);
                await Assert.That(config.WindowWidth).IsEqualTo(1280);
                await Assert.That(config.WindowHeight).IsEqualTo(800);
                await Assert.That(config.WindowState).IsEqualTo(2);
                await Assert.That(config.Volume).IsEqualTo(0.25f);
                await Assert.That(config.Vsync).IsEqualTo(0);
                await Assert.That(config.DisplayFps).IsEqualTo(0);
                await Assert.That(config.QuickFilePreview).IsEqualTo(3);
                await Assert.That(config.OpenExplorerOnStart).IsEqualTo(0);
                await Assert.That(config.TextViewerFontSize).IsEqualTo(12);
                await Assert.That(config.PackageGridView).IsEqualTo(0);
                await Assert.That(config.PackageGridSize).IsEqualTo(4);
                await Assert.That(config._VERSION_DO_NOT_MODIFY).IsEqualTo(17);
                await Assert.That(config.Update).IsEqualTo(new AppUpdateState
                {
                    CheckAutomatically = false,
                    Channel = UpdateChannel.Dev,
                    NextCheck = "2026-12-27T10:00:00",
                    Version = "21.2.0+549c8410691e3cc44a6cd6258bbba7170b1e25bf",
                    LatestDevBuild = 7125,
                    LatestStableVersion = "20.0",
                });
            }
        }

        [Test]
        [Arguments("")]
        [Arguments("\"KeyOfANewerVersion\" \"1\" \"ObjectOfANewerVersion\" { \"Theme\" \"2\" } \"Update\" { \"Unknown\" \"1\" }")]
        public async Task MissingKeysKeepTheirDefaults(string settings)
        {
            var config = SettingsFile.Read(CreateFile(settings));

            var defaults = new AppConfig
            {
                // Lists are only equal to themselves
                GameSearchPaths = config.GameSearchPaths,
                BookmarkedFiles = config.BookmarkedFiles,
                RecentFiles = config.RecentFiles,
                SavedCameras = config.SavedCameras,

                OpenDirectory = "",
                SaveDirectory = "",
                Theme = 0,
                MaxTextureSize = 10240,
                ShadowResolution = 2048,
                FieldOfView = 90,
                ViewmodelFieldOfView = 64,
                MouseSensitivity = 4,
                SmoothCameraEnabled = true,
                SmoothTransitions = null,
                AntiAliasingSamples = 8,
                WindowTop = 0,
                WindowLeft = 0,
                WindowWidth = 0,
                WindowHeight = 0,
                WindowState = 0,
                Volume = 0.5f,
                Vsync = 1,
                DisplayFps = 1,
                QuickFilePreview = 0,
                OpenExplorerOnStart = 1,
                TextViewerFontSize = 10,
                PackageGridView = 1,
                PackageGridSize = 2,
                _VERSION_DO_NOT_MODIFY = 0,
                Update = new AppUpdateState
                {
                    CheckAutomatically = true,
                    Channel = UpdateChannel.Stable,
                    NextCheck = "",
                    Version = "",
                    LatestDevBuild = 0,
                    LatestStableVersion = "",
                },
            };

            await Assert.That(config).IsEqualTo(defaults);
            await Assert.That(config.GameSearchPaths.Count + config.BookmarkedFiles.Count + config.RecentFiles.Count + config.SavedCameras.Count).IsEqualTo(0);
        }

        [Test]
        [Arguments("Theme", "-3", -3)]
        [Arguments("Theme", "7", 7)]
        [Arguments("theme", "1", 1)]
        [Arguments("MaxTextureSize", "10241", 10240)]
        [Arguments("MaxTextureSize", "0", 10240)]
        [Arguments("MaxTextureSize", "-1", 10240)]
        [Arguments("ShadowResolution", "4097", 4096)]
        [Arguments("ShadowResolution", "0", 2048)]
        [Arguments("AntiAliasingSamples", "-1", 0)]
        [Arguments("AntiAliasingSamples", "65", 64)]
        [Arguments("Vsync", "-1", -1)]
        [Arguments("TextViewerFontSize", "7", 8)]
        [Arguments("TextViewerFontSize", "25", 24)]
        [Arguments("TextViewerFontSize", "16.6", 17)]
        [Arguments("TextViewerFontSize", "16.5", 16)]
        [Arguments("PackageGridSize", "-1", 0)]
        [Arguments("PackageGridSize", "5", 4)]
        public async Task WholeNumbersAreRoundedAndLimited(string key, string value, int expected)
        {
            var config = SettingsFile.Read(CreateFile($"\"{key}\" \"{value}\""));
            var property = typeof(AppConfig).GetProperties().Single(property => property.Name.Equals(key, StringComparison.OrdinalIgnoreCase));

            await Assert.That(property.GetValue(config)).IsEqualTo(expected);
        }

        [Test]
        [Arguments("HorizontalFieldOfView", nameof(AppConfig.FieldOfView), "0", 90)]
        [Arguments("HorizontalFieldOfView", nameof(AppConfig.FieldOfView), "0.5", 1)]
        [Arguments("HorizontalFieldOfView", nameof(AppConfig.FieldOfView), "171", 170)]
        [Arguments("HorizontalFieldOfView", nameof(AppConfig.FieldOfView), "NaN", float.NaN)]
        [Arguments("ViewmodelFieldOfView", nameof(AppConfig.ViewmodelFieldOfView), "39", 40)]
        [Arguments("ViewmodelFieldOfView", nameof(AppConfig.ViewmodelFieldOfView), "81", 80)]
        [Arguments("MouseSensitivity", nameof(AppConfig.MouseSensitivity), "-1", 0)]
        [Arguments("MouseSensitivity", nameof(AppConfig.MouseSensitivity), "8.5", 8)]
        [Arguments("Volume", nameof(AppConfig.Volume), "-0.5", 0)]
        [Arguments("Volume", nameof(AppConfig.Volume), "1.5", 1)]
        public async Task DecimalNumbersAreLimited(string key, string property, string value, float expected)
        {
            var config = SettingsFile.Read(CreateFile($"\"{key}\" \"{value}\""));

            await Assert.That(typeof(AppConfig).GetProperty(property)!.GetValue(config)).IsEqualTo(expected);
        }

        [Test]
        [Arguments("1", true)]
        [Arguments("0", false)]
        [Arguments("2", true)]
        [Arguments("True", true)]
        [Arguments("false", false)]
        public async Task ReadsYesAndNo(string value, bool expected)
        {
            var config = SettingsFile.Read(CreateFile($"\"SmoothCameraEnabled\" \"{value}\""));

            await Assert.That(config.SmoothCameraEnabled).IsEqualTo(expected);
        }

        [Test]
        [Arguments("0", UpdateChannel.Stable)]
        [Arguments("1", UpdateChannel.Dev)]
        [Arguments("7", UpdateChannel.Stable)]
        public async Task UnknownUpdateChannelIsStable(string value, object expected)
        {
            var config = SettingsFile.Read(CreateFile($"\"Update\" {{ \"Channel\" \"{value}\" }}"));

            await Assert.That((object)config.Update.Channel).IsEqualTo(expected);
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
