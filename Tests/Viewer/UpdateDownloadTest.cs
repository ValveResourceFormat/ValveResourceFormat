using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using ValvePak;
using ValveResourceFormat.App.Configuration;

namespace Tests.Viewer
{
    /// <summary>Tests of the download of an update, with answers of their own. The file is an assembly, whose version can be read on all systems.</summary>
    public sealed class UpdateDownloadTest : IDisposable
    {
        private const string FileUrl = "https://test/build.exe";
        private const string NewerFileUrl = "https://test/newer.exe";

        private static readonly byte[] FileBytes = File.ReadAllBytes(typeof(Package).Assembly.Location);
        private static readonly string FileHash = Convert.ToHexStringLower(SHA256.HashData(FileBytes));
        private static readonly Version FileVersion = Version.Parse(FileVersionInfo.GetVersionInfo(typeof(Package).Assembly.Location).FileVersion!);

        /// <summary>Server with files by address. All other addresses are gone.</summary>
        private sealed class Server(params string[] urls) : HttpMessageHandler
        {
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                if (!urls.Contains(request.RequestUri!.ToString()))
                {
                    return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
                }

                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(FileBytes) });
            }
        }

        /// <summary>Receiver of the progress, which cancels at a step.</summary>
        private sealed class Progress(string? cancelledStep = null) : IProgress<string>, IProgress<int>, IDisposable
        {
            private readonly CancellationTokenSource Stopping = new();

            public CancellationToken Token => Stopping.Token;

            public int Part { get; private set; }

            public int Total { get; private set; }

            public void Dispose() => Stopping.Dispose();

            public void Report(string value)
            {
                if (cancelledStep != null && value.Contains(cancelledStep, StringComparison.Ordinal))
                {
                    Stopping.Cancel();
                }
            }

            public void Report(int value) => Part = value;

            public void SetTotal(int total) => Total = total;
        }

        /// <summary>Error of the provenance check, or null for a build with a good attestation.</summary>
        private Exception? ProvenanceError;

        /// <summary>Offer after another request to the update server.</summary>
        private Func<UpdateOffer?> FindLatestOffer = static () => null;

        private readonly string Folder = Directory.CreateTempSubdirectory(nameof(UpdateDownloadTest)).FullName;

        public void Dispose() => Directory.Delete(Folder, recursive: true);

        /// <summary>Sets the answers for the installer. A test method itself must not set fields.</summary>
        private void SetAnswers(Func<UpdateOffer?> findLatestOffer, Exception? provenanceError = null)
        {
            FindLatestOffer = findLatestOffer;
            ProvenanceError = provenanceError;
        }

        private static UpdateOffer CreateOffer(string url, string? version = null, long? size = null, string? hash = null)
        {
            var asset = new UpdateManifest.Asset { Url = url, Size = size ?? FileBytes.Length, Sha256 = hash ?? FileHash, Provenance = "https://test/provenance" };
            var manifest = new UpdateManifest
            {
                Stable = new()
                {
                    Version = version ?? FileVersion.ToString(2),
                    Assets = new() { [RuntimeInformation.RuntimeIdentifier] = asset },
                },
            };

            return UpdateOffer.Create(manifest, UpdateChannel.Stable, new Version(0, 0, 1), UpdateChannel.Stable);
        }

        private async Task<DownloadedUpdate> DownloadAsync(UpdateOffer offer, Progress progress, params string[] urls)
        {
            using var server = new Server(urls);
            using var client = new HttpClient(server);
            var installer = new UpdateInstaller(client, VerifyProvenanceAsync, async () => FindLatestOffer(), Folder);
            return await installer.DownloadAsync(offer.Build!, offer.Download!, progress, progress.SetTotal, progress, progress.Token);
        }

        private async Task VerifyProvenanceAsync(UpdateBuild build, UpdateDownload download, CancellationToken cancellationToken)
        {
            await Task.Yield();

            if (ProvenanceError != null)
            {
                throw ProvenanceError;
            }
        }

        /// <summary>Asserts that the download fails with a message, and leaves no file.</summary>
        private async Task AssertFails<T>(string message, UpdateOffer offer, params string[] urls) where T : Exception
        {
            using var progress = new Progress();
            var error = await Assert.That(() => (Task)DownloadAsync(offer, progress, urls)).Throws<T>();

            await Assert.That(error!.Message).Contains(message);
            await Assert.That(Directory.GetFiles(Folder)).IsEmpty();
        }

        [Test]
        public async Task GoodFileIsKeptUntilItIsDisposed()
        {
            using var progress = new Progress();

            using (var update = await DownloadAsync(CreateOffer(FileUrl), progress, FileUrl))
            {
                await Assert.That((await File.ReadAllBytesAsync(update.Path)).AsSpan().SequenceEqual(FileBytes)).IsTrue();
                await Assert.That(progress.Part).IsEqualTo(UpdateInstaller.ProgressSteps);
                await Assert.That(progress.Total).IsEqualTo(UpdateInstaller.ProgressSteps);
            }

            await Assert.That(Directory.GetFiles(Folder)).IsEmpty();
        }

        [Test]
        public async Task WrongFileIsRefused()
        {
            await AssertFails<InvalidDataException>("bytes", CreateOffer(FileUrl, size: FileBytes.Length + 1), FileUrl);
            await AssertFails<InvalidDataException>("hash", CreateOffer(FileUrl, hash: new string('0', 64)), FileUrl);
            await AssertFails<InvalidDataException>("version", CreateOffer(FileUrl, version: "999.0"), FileUrl);
        }

        [Test]
        public async Task FileWithoutProvenanceIsRefused()
        {
            SetAnswers(static () => null, new InvalidDataException("Not proven"));
            await AssertFails<InvalidDataException>("Not proven", CreateOffer(FileUrl), FileUrl);
        }

        [Test]
        public async Task NewerBuildReplacesOneThatIsGone()
        {
            SetAnswers(static () => CreateOffer(NewerFileUrl));
            using var progress = new Progress();
            using var update = await DownloadAsync(CreateOffer(FileUrl), progress, NewerFileUrl);

            await Assert.That(Directory.GetFiles(Folder).Single()).IsEqualTo(update.Path);
        }

        [Test]
        public async Task BuildThatIsGoneFailsWithoutANewerOne()
        {
            await AssertFails<HttpRequestException>("404", CreateOffer(FileUrl));

            SetAnswers(static () => CreateOffer(FileUrl));
            await AssertFails<HttpRequestException>("404", CreateOffer(FileUrl));

            // The newer one is gone too
            SetAnswers(static () => CreateOffer(NewerFileUrl));
            await AssertFails<HttpRequestException>("404", CreateOffer(FileUrl));

            // Only the attestations are gone
            SetAnswers(static () => CreateOffer(NewerFileUrl), new HttpRequestException("404", null, HttpStatusCode.NotFound));
            await AssertFails<HttpRequestException>("404", CreateOffer(FileUrl), FileUrl, NewerFileUrl);

            SetAnswers(static () => throw new TaskCanceledException("Time limit"));
            await AssertFails<TaskCanceledException>("Time limit", CreateOffer(FileUrl));
        }

        [Test]
        [Arguments(" MB")]
        [Arguments("Verifying…")]
        [Arguments("Verifying build provenance…")]
        [Arguments("Checking for a newer build…")]
        public async Task CancelLeavesNoFile(string step)
        {
            SetAnswers(static () => CreateOffer(NewerFileUrl));
            var isGone = step.StartsWith("Checking", StringComparison.Ordinal);
            using var progress = new Progress(step);
            var url = isGone ? NewerFileUrl : FileUrl;

            await Assert.That(() => (Task)DownloadAsync(CreateOffer(FileUrl), progress, url)).Throws<OperationCanceledException>();
            await Assert.That(progress.Token.IsCancellationRequested).IsTrue();
            await Assert.That(Directory.GetFiles(Folder)).IsEmpty();
        }
    }
}
