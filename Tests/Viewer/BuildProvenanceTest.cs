using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Sigstore;
using ValveResourceFormat.App.Configuration;

namespace Tests.Viewer
{
    /// <summary>Tests of the origin of a build without the network, with the attestations of release 21.2.</summary>
    public class BuildProvenanceTest
    {
        /// <summary>Server with the same answer to each request.</summary>
        private sealed class Server(string answer) : HttpMessageHandler
        {
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
                => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(answer) });
        }

        private const string Release = "21.2";
        private const string ReleaseHash = "9b34ffe821541995bb9713eea615957c164ec75f73d4172f64064ce8ae999f87";

        private static readonly string Folder = Path.Combine(AppContext.BaseDirectory, "Files", "Updates");
        private static readonly string Attestations = File.ReadAllText(Path.Combine(Folder, "attestations.json"));

        // The last one is build provenance, the first one only tells about the release
        private static readonly string Provenance = JsonNode.Parse(Attestations)![1]!.ToJsonString();

        private static readonly TrustedRoot Root = TrustedRoot.Deserialize(File.ReadAllText(Path.Combine(Folder, "trusted_root.json")));

        /// <summary>Creates a verifier for one test, because two threads can't share one.</summary>
        private static SigstoreVerifier CreateVerifier() => new(new InMemoryTrustRootProvider(Root));

        private static async Task VerifyAsync(string answer, string hash = ReleaseHash, string tag = Release)
        {
            using var server = new Server(answer);
            using var client = new HttpClient(server);
            var download = new UpdateDownload("https://test/file", hash, null, "https://test/provenance");
            await new BuildProvenance(client, CreateVerifier()).VerifyAsync(UpdateBuild.FromStable(tag)!, download, CancellationToken.None);
        }

        private static async Task AssertRefuses(string reason, Func<Task> verify)
        {
            var error = await Assert.That(verify).Throws<InvalidDataException>();
            await Assert.That(error!.Message).Contains(reason);
        }

        [Test]
        public async Task OneGoodAttestationIsEnough()
        {
            await VerifyAsync(Attestations);
            await VerifyAsync($"[{{}}, 5, {Provenance}]");
        }

        [Test]
        public async Task WrongStatementIsRefused()
        {
            var changed = JsonNode.Parse(Provenance)!;
            var signature = changed["dsseEnvelope"]!["signatures"]![0]!;
            var bytes = Convert.FromBase64String((string)signature["sig"]!);
            bytes[^1] ^= 1;
            signature["sig"] = Convert.ToBase64String(bytes);

            await AssertRefuses("No build provenance was found", static () => VerifyAsync("[]"));
            await AssertRefuses("is not build provenance", static () => VerifyAsync($"[{JsonNode.Parse(Attestations)![0]!.ToJsonString()}]"));
            await AssertRefuses("does not describe the downloaded file", static () => VerifyAsync(Attestations, hash: new string('0', 64)));
            await AssertRefuses("could not be verified", () => VerifyAsync($"[{changed.ToJsonString()}]"));
            await AssertRefuses("could not be verified", static () => VerifyAsync(Attestations, tag: "21.1"));
        }

        /// <summary>Changes one expected value at a time, because nobody can sign as somebody else for a test.</summary>
        [Test]
        [Arguments("")]
        [Arguments("Issuer")]
        [Arguments("Workflow")]
        [Arguments("RepositoryId")]
        [Arguments("OwnerId")]
        [Arguments("Ref")]
        [Arguments("Runner")]
        public async Task EachValueOfTheSignerCounts(string changed)
        {
            var policy = BuildProvenance.CreatePolicy($"refs/tags/{Release}");
            var signer = policy.CertificateIdentity!;
            var extensions = signer.Extensions!;

            switch (changed)
            {
                case "Issuer":
                    signer.Issuer = "https://accounts.google.com";
                    break;
                case "Workflow":
                    signer.SubjectAlternativeNamePattern = signer.SubjectAlternativeNamePattern!.Replace("build", "other", StringComparison.Ordinal);
                    break;
                case "RepositoryId":
                    extensions.SourceRepositoryIdentifier = "1";
                    break;
                case "OwnerId":
                    extensions.SourceRepositoryOwnerIdentifier = "1";
                    break;
                case "Ref":
                    extensions.SourceRepositoryRef = "refs/heads/master";
                    break;
                case "Runner":
                    extensions.RunnerEnvironment = "self-hosted";
                    break;
            }

            var (isValid, _) = await CreateVerifier().TryVerifyDigestAsync(Convert.FromHexString(ReleaseHash), HashAlgorithmType.Sha256, SigstoreBundle.Deserialize(Provenance), policy);

            await Assert.That(isValid).IsEqualTo(changed.Length == 0);
        }

        [Test]
        [Arguments("https://github.com/a/b/build.yml", "https://github.com/a/b/build.yml", true)]
        [Arguments("https://github.com/x/y/reusable.yml", "https://github.com/a/b/build.yml", false)]
        [Arguments(null, null, false)]
        public async Task ReusableWorkflowIsRefused(string? signer, string? started, bool isAccepted)
        {
            var extensions = new FulcioCertificateExtensions { BuildSignerUri = signer, BuildConfigUri = started };

            await Assert.That(BuildProvenance.IsSignedByStartedWorkflow(extensions)).IsEqualTo(isAccepted);
            await Assert.That(BuildProvenance.IsSignedByStartedWorkflow(null)).IsFalse();
        }
    }
}
