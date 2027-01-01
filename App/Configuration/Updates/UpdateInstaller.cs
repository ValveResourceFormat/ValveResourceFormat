using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Threading;
using System.Threading.Tasks;

namespace ValveResourceFormat.App.Configuration;

/// <summary>Downloads an offered build, verifies the file and the origin, and swaps it in for the running executable. Never on the UI thread.</summary>
/// <param name="client">Client without a time limit.</param>
/// <param name="verifyProvenance">Method that throws unless the CI has made the file, as <see cref="BuildProvenance.VerifyAsync"/>.</param>
/// <param name="findLatestOffer">Method that asks the update server again, for when a build is gone.</param>
/// <param name="folder">Folder for the download.</param>
internal sealed class UpdateInstaller(HttpClient client, Func<UpdateBuild, UpdateDownload, CancellationToken, Task> verifyProvenance, Func<Task<UpdateOffer?>> findLatestOffer, string folder)
{
    /// <summary>Starts the viewer as an elevated installer, followed by the download path and its SHA-256.</summary>
    public const string ElevatedInstallArgument = "--install-update";

    /// <summary>Largest value that a download reports.</summary>
    public const int ProgressSteps = 1000;

    /// <summary>ERROR_CANCELLED of Windows, for a declined prompt.</summary>
    private const int ErrorCancelled = 1223;

    /// <summary>Downloads and verifies the offered build, or a newer one when the server has deleted that. An error or a cancel leaves no file.</summary>
    /// <param name="build">Build to download.</param>
    /// <param name="download">File of the build.</param>
    /// <param name="step">Receiver of the current step as a text.</param>
    /// <param name="setTotal">Callback for <see cref="ProgressSteps"/>, once the answer is there and the size is known.</param>
    /// <param name="part">Receiver of the downloaded part, from 0 to <see cref="ProgressSteps"/>.</param>
    /// <param name="cancellationToken">Token that stops the work.</param>
    public async Task<DownloadedUpdate> DownloadAsync(UpdateBuild build, UpdateDownload download, IProgress<string> step, Action<int> setTotal, IProgress<int> part, CancellationToken cancellationToken)
    {
        try
        {
            return await DownloadVerifiedAsync(build, download, step, setTotal, part, cancellationToken);
        }
        catch (HttpRequestException e) when (e.StatusCode == HttpStatusCode.NotFound)
        {
            // A dev build's file and provenance are removed once newer ones are published, the manifest names the one to get instead
            step.Report("Checking for a newer build…");

            // The manifest request is shared with other checks, so cancelling only stops waiting for it
            var newerOffer = await findLatestOffer().WaitAsync(cancellationToken);

            if (newerOffer is not { Build: { } newerBuild, Download: { } newerDownload } || newerDownload.Url == download.Url)
            {
                throw;
            }

            return await DownloadVerifiedAsync(newerBuild, newerDownload, step, setTotal, part, cancellationToken);
        }
    }

    // The provenance is looked up by the hash the manifest promises while the file downloads,
    // and covers the file once it is verified to have that hash
    private async Task<DownloadedUpdate> DownloadVerifiedAsync(UpdateBuild build, UpdateDownload download, IProgress<string> step, Action<int> setTotal, IProgress<int> part, CancellationToken cancellationToken)
    {
        // A random name in the user's own folder cannot be planted ahead of time by anyone else
#pragma warning disable CA2000 // Disposed after an error, and otherwise by the caller
        var update = new DownloadedUpdate(build, Path.Combine(folder, Path.GetRandomFileName()), download.Sha256);
#pragma warning restore CA2000

        using var provenanceCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var provenance = verifyProvenance(build, download, provenanceCancellation.Token);

        try
        {
            var (size, hash) = await DownloadFileAsync(download, update.Path, step, setTotal, part, cancellationToken);

            step.Report("Verifying…");
            VerifyFile(update, download, size, hash);

            step.Report("Verifying build provenance…");
            await provenance;

            // Nothing before looks at the token when the provenance was ready early
            cancellationToken.ThrowIfCancellationRequested();
            return update;
        }
        catch
        {
            // The first failure is the one to report, the provenance check only has to stop
            await provenanceCancellation.CancelAsync();
            await provenance.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            update.Dispose();
            throw;
        }
    }

    private async Task<(long Size, string Hash)> DownloadFileAsync(UpdateDownload download, string path, IProgress<string> step, Action<int> setTotal, IProgress<int> part, CancellationToken cancellationToken)
    {
        using var response = await client.GetAsync(new Uri(download.Url), HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        response.EnsureSuccessStatusCode();

        var totalBytes = response.Content.Headers.ContentLength ?? download.Size ?? 0;
        var totalMegabytes = totalBytes / 1024f / 1024f;

        if (totalBytes > 0)
        {
            setTotal(ProgressSteps);
        }

        void ReportProgress(long written)
        {
            var megabytes = written / 1024f / 1024f;

            if (totalBytes > 0)
            {
                part.Report((int)(written * ProgressSteps / totalBytes));
                step.Report(string.Create(CultureInfo.InvariantCulture, $"{megabytes:F1} MB of {totalMegabytes:F1} MB"));
            }
            else
            {
                step.Report(string.Create(CultureInfo.InvariantCulture, $"{megabytes:F1} MB"));
            }
        }

        using var source = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 16, FileOptions.Asynchronous);
        using var destination = new HashingProgressStream(file, ReportProgress);

        await source.CopyToAsync(destination, cancellationToken);

        return (destination.BytesWritten, destination.GetHash());
    }

    private static void VerifyFile(DownloadedUpdate update, UpdateDownload download, long actualSize, string actualHash)
    {
        if (download.Size is { } expectedSize && actualSize != expectedSize)
        {
            throw new InvalidDataException($"Downloaded {actualSize} bytes but expected {expectedSize} bytes.");
        }

        ExecutableSwap.VerifyHash(actualHash, download.Sha256);

        // The file is what the manifest promised, now make sure the manifest promised the right build
        var fileVersion = FileVersionInfo.GetVersionInfo(update.Path).FileVersion;

        if (!Version.TryParse(fileVersion, out var version) || !update.Build.Matches(version))
        {
            throw new InvalidDataException($"The downloaded file reports version {fileVersion} instead of {update.Build.Text}.");
        }
    }

    /// <summary>Puts a verified update in place of the running executable. Can't be cancelled, and can wait for the user. Deletes the download, unless the result is <see cref="InstallResult.NotReplaceable"/>.</summary>
    /// <param name="exePath">Path of the running executable.</param>
    /// <param name="update">Update to install.</param>
    /// <exception cref="IOException">The update could not be installed. The message says so when the old executable could not be put back.</exception>
    public static InstallResult Install(string exePath, DownloadedUpdate update)
    {
        if (!ExecutableSwap.IsSingleFileBundle(exePath))
        {
            return InstallResult.NotReplaceable;
        }

        try
        {
            BundledAssemblies.LoadAll();

            if (!ExecutableSwap.IsDirectoryWritable(Path.GetDirectoryName(exePath)!))
            {
                return StartElevatedInstall(exePath, update);
            }

            ExecutableSwap.Swap(exePath, update.Path, update.Sha256);
            return InstallResult.Installed;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new IOException($"The update was verified but could not be installed over {exePath}. {e.Message}", e);
        }
        finally
        {
            update.Dispose();
        }
    }

    /// <summary>Runs <see cref="InstallElevated"/> in a process with administrator rights, and waits for the end.</summary>
    private static InstallResult StartElevatedInstall(string exePath, DownloadedUpdate update)
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo(exePath)
            {
                Arguments = $"{ElevatedInstallArgument} \"{update.Path}\" {update.Sha256}",
                UseShellExecute = true,
                Verb = "runas",
            }) ?? throw new IOException("Failed to start the elevated installer.");

            process.WaitForExit();

            if (process.ExitCode != 0)
            {
                throw new IOException(Marshal.GetExceptionForHR(process.ExitCode)?.Message ?? $"The elevated installer failed with code {process.ExitCode}.");
            }

            return InstallResult.Installed;
        }
        catch (Win32Exception e) when (e.NativeErrorCode == ErrorCancelled)
        {
            return InstallResult.Declined;
        }
    }

    /// <summary>Installs a downloaded update over the running executable, in the process of <see cref="StartElevatedInstall"/>.</summary>
    /// <returns>Exit code of the process, zero on success and the HRESULT of the error otherwise.</returns>
    [SupportedOSPlatform("windows10.0.19041")]
    public static int InstallElevated(string downloadPath, string expectedHash)
    {
        var exePath = Environment.ProcessPath!;

        if (Settings.SkipOutsideChange($"install {downloadPath} over {exePath}"))
        {
            return 0;
        }

        try
        {
            ExecutableSwap.Swap(exePath, downloadPath, expectedHash);
        }
        catch (Exception e)
        {
            return e.HResult;
        }

        ExecutableSwap.DeleteReplacedAtNextStart(exePath);
        return 0;
    }
}
