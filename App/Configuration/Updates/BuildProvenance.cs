using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Sigstore;
using ValveResourceFormat.UI.Base;

namespace ValveResourceFormat.App.Configuration;

/// <summary>Verifies with signed attestations that the CI of the project has made a file. Any thread.</summary>
/// <param name="client">Client that asks for the attestations.</param>
/// <param name="verifier">Verifier of the signatures.</param>
internal sealed class BuildProvenance(HttpClient client, SigstoreVerifier verifier)
{
    private const string RepositoryId = "42366054";
    private const string RepositoryOwnerId = "142305535";
    private const string Workflow = ".github/workflows/build.yml";
    private const string PredicateType = "https://slsa.dev/provenance/v1";

    /// <summary>Verifies that one attestation of a build names the promised hash. The caller compares that hash with the file.</summary>
    /// <param name="build">Build that the file belongs to.</param>
    /// <param name="download">File with the promised hash and the address of the attestations.</param>
    /// <param name="cancellationToken">Token that stops the requests.</param>
    /// <exception cref="InvalidDataException">No attestation is good.</exception>
    public async Task VerifyAsync(UpdateBuild build, UpdateDownload download, CancellationToken cancellationToken)
    {
        using var response = await client.GetAsync(new Uri(download.ProvenanceUrl), cancellationToken);
        response.EnsureSuccessStatusCode();

        using var content = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var document = await JsonDocument.ParseAsync(content, cancellationToken: cancellationToken);

        var policy = CreatePolicy(build.GitRef);
        var failure = "No build provenance was found for the downloaded file.";

        foreach (var bundle in document.RootElement.EnumerateArray())
        {
            // One unusable bundle must not stop the others from being tried
            try
            {
                await VerifyBundleAsync(SigstoreBundle.Deserialize(bundle.GetRawText()), download.Sha256, policy, cancellationToken);
                return;
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                failure = e.Message;
            }
        }

        throw new InvalidDataException($"The build provenance of the downloaded file could not be verified. {failure}");
    }

    private async Task VerifyBundleAsync(SigstoreBundle bundle, string hash, VerificationPolicy policy, CancellationToken cancellationToken)
    {
        // The library proves who signed the statement, the statement itself must still be
        // build provenance that names our file
        var statement = bundle.DsseEnvelope?.GetStatement();

        if (statement?.PredicateType != PredicateType)
        {
            throw new InvalidDataException("The attestation is not build provenance.");
        }

        if (!statement.Subject.Any(subject => subject.Digest.TryGetValue("sha256", out var digest) && digest.Equals(hash, StringComparison.OrdinalIgnoreCase)))
        {
            throw new InvalidDataException("The attestation does not describe the downloaded file.");
        }

        var (isValid, result) = await verifier.TryVerifyDigestAsync(Convert.FromHexString(hash), HashAlgorithmType.Sha256, bundle, policy, cancellationToken);

        if (!isValid)
        {
            throw new InvalidDataException(result?.FailureReason);
        }

        if (!IsSignedByStartedWorkflow(result?.SignerIdentity?.Extensions))
        {
            throw new InvalidDataException("The attestation was not signed by the workflow that started the build.");
        }

        Log.Info(nameof(BuildProvenance), $"Verified build provenance signed by {result?.SignerIdentity}");
    }

    /// <summary>Creates the rules for who may sign a build.</summary>
    /// <param name="gitRef">Branch or tag of the build.</param>
    internal static VerificationPolicy CreatePolicy(string gitRef)
    {
        // The owner and repository names are open, as the numeric ids below survive a rename or transfer
        var signerPattern = $@"^https://github\.com/[^/]+/[^/]+/{Regex.Escape(Workflow)}@{Regex.Escape(gitRef)}$";

        return new VerificationPolicy
        {
            CertificateIdentity = new CertificateIdentity
            {
                Issuer = "https://token.actions.githubusercontent.com",
                SubjectAlternativeNamePattern = signerPattern,
                Extensions = new CertificateExtensionPolicy
                {
                    SourceRepositoryIdentifier = RepositoryId,
                    SourceRepositoryOwnerIdentifier = RepositoryOwnerId,
                    SourceRepositoryRef = gitRef,
                    RunnerEnvironment = "github-hosted",
                },
            },
        };
    }

    /// <summary>Whether the signer is the workflow that has started the build. A reusable workflow signs as its own file, which can live in any repository.</summary>
    /// <param name="signer">Values in the certificate of the signer, or null for none.</param>
    internal static bool IsSignedByStartedWorkflow(FulcioCertificateExtensions? signer)
        => signer?.BuildSignerUri != null && signer.BuildSignerUri == signer.BuildConfigUri;
}
