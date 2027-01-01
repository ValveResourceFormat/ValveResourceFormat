using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading.Tasks;
using ValveResourceFormat.App.Configuration;

namespace Tests.Viewer
{
    /// <summary>Tests of the update check without the network, for a running dev or stable build 21.2.7000.</summary>
    public class UpdateTest
    {
        private static readonly Version Current = new(21, 2, 7000);

        private static UpdateChannel GetChannel(bool isStable) => isStable ? UpdateChannel.Stable : UpdateChannel.Dev;

        [Test]
        [Arguments("21.3", false, true, true, true)]
        [Arguments("22.0", true, true, true, true)]
        [Arguments("21.2", false, true, false, true)]
        [Arguments("21.1", false, true, false, true)]
        [Arguments("21.2", true, true, false, false)]
        [Arguments("21.1", true, true, false, false)]
        [Arguments("v21.3", false, false, false, false)]
        [Arguments("22", false, false, false, false)]
        [Arguments(null, false, false, false, false)]
        public async Task StableReleaseIsOffered(string? version, bool runsStable, bool hasBuild, bool isNewer, bool canInstall)
        {
            var manifest = new UpdateManifest { Stable = new() { Version = version }, Dev = new() { BuildNumber = 9000 } };
            var offer = UpdateOffer.Create(manifest, UpdateChannel.Stable, Current, GetChannel(runsStable));

            await AssertOffer(offer, hasBuild, isNewer, canInstall);
        }

        [Test]
        [Arguments(7001, false, true, true, true)]
        [Arguments(7001, true, true, true, true)]
        [Arguments(7000, false, true, false, false)]
        [Arguments(6999, true, true, false, true)]
        [Arguments(0, true, false, false, false)]
        [Arguments(-1, true, false, false, false)]
        public async Task DevBuildIsOffered(int buildNumber, bool runsStable, bool hasBuild, bool isNewer, bool canInstall)
        {
            var manifest = new UpdateManifest { Stable = new() { Version = "30.0" }, Dev = new() { BuildNumber = buildNumber } };
            var offer = UpdateOffer.Create(manifest, UpdateChannel.Dev, Current, GetChannel(runsStable));

            await AssertOffer(offer, hasBuild, isNewer, canInstall);
        }

        private static async Task AssertOffer(UpdateOffer offer, bool hasBuild, bool isNewer, bool canInstall)
        {
            await Assert.That(offer.Build != null).IsEqualTo(hasBuild);
            await Assert.That(offer.Build?.IsNewerThan(Current) == true).IsEqualTo(isNewer);
            await Assert.That(offer.CanInstall).IsEqualTo(canInstall);
        }

        [Test]
        [Arguments(true, "21.3", 7001, "21.3")]
        [Arguments(false, "21.3", 7001, "dev build 7001")]
        [Arguments(true, "21.2", 7001, "dev build 7001")]
        [Arguments(false, "21.3", 7000, "21.3")]
        [Arguments(true, "21.2", 7000, null)]
        [Arguments(false, "", 0, null)]
        public async Task SelectedChannelGoesFirst(bool selectsStable, string stable, int dev, string? expected)
        {
            var recorded = new AppUpdateState { Channel = GetChannel(selectsStable), LatestStableVersion = stable, LatestDevBuild = dev };

            await Assert.That(UpdateBuild.FindNewer(recorded, Current)?.Text).IsEqualTo(expected);
        }

        [Test]
        [Arguments("https://a/b.exe", "https://a/b.json", true)]
        [Arguments("http://a/b.exe", "https://a/b.json", false)]
        [Arguments("https://a/b.exe", "http://a/b.json", false)]
        [Arguments("https://a/b.exe", null, false)]
        public async Task OnlyAFileThatCanBeVerifiedIsOffered(string file, string? provenance, bool isOffered)
        {
            var provenanceText = provenance == null ? "null" : $"\"{provenance}\"";
            var json = $$"""
                {
                    "unknown": [{}],
                    "dev": {
                        "buildNumber": 7001,
                        "assets": {
                            "other": {},
                            "{{RuntimeInformation.RuntimeIdentifier}}": { "name": "b.exe", "url": "{{file}}", "size": 5, "sha256": "ab", "provenance": {{provenanceText}} }
                        }
                    }
                }
                """;
            var manifest = JsonSerializer.Deserialize(json, UpdateManifestContext.Default.UpdateManifest)!;
            var offer = UpdateOffer.Create(manifest, UpdateChannel.Dev, Current, UpdateChannel.Dev);
            var expected = isOffered ? new UpdateDownload("https://a/b.exe", "ab", 5, "https://a/b.json") : null;

            await Assert.That(offer.Build?.BuildNumber).IsEqualTo(7001);
            await Assert.That(offer.Download).IsEqualTo(expected);
        }

        [Test]
        [NotInParallel(nameof(Settings))]
        public async Task MissingChannelKeepsTheRecordedBuild()
        {
            Settings.Change(static _ => new AppConfig { Update = new() { LatestStableVersion = "20.0", LatestDevBuild = 7001 } });
            UpdateChecker.Apply(new UpdateManifest { Dev = new() { BuildNumber = 7002 } });

            var recorded = Settings.Config.Update;
            Settings.Change(static _ => new AppConfig());

            await Assert.That(recorded.LatestDevBuild).IsEqualTo(7002);
            await Assert.That(recorded.LatestStableVersion).IsEqualTo("20.0");
        }
    }
}
