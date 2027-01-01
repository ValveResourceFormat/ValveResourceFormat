using System.IO;
using System.Runtime.Versioning;
using System.Threading;
using System.Threading.Tasks;
using ValveResourceFormat.App.Platform;
using ValveResourceFormat.UI.Base;

namespace ValveResourceFormat.App.Configuration;

/// <summary>Puts an executable in place of one that may be running, and removes the files the swap leaves behind.</summary>
internal static class ExecutableSwap
{
    // Older and newer builds look for the same names
    private const string ReplacedSuffix = ".old";
    private const string PendingSuffix = ".new";

    private const int SwapAttempts = 5;
    private const int DeleteAttempts = 30;
    private static readonly TimeSpan SwapRetryDelay = TimeSpan.FromMilliseconds(500);
    private static readonly TimeSpan DeleteRetryDelay = TimeSpan.FromSeconds(1);

    /// <summary>
    /// Whether a downloaded file can replace the executable. A single file publish has nothing but the bundle on disk.
    /// A debug build has the managed assembly next to its apphost.
    /// </summary>
    public static bool IsSingleFileBundle(string exePath) => !File.Exists(Path.ChangeExtension(exePath, ".dll"));

    /// <summary>Deletes a file, or returns false when that is not possible at the moment.</summary>
    public static bool TryDelete(string path)
    {
        try
        {
            File.Delete(path);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>
    /// Whether files can be created in a folder. Only a try can tell, because a running executable
    /// and a folder without write access both fail with access denied.
    /// </summary>
    public static bool IsDirectoryWritable(string directory)
    {
        try
        {
            using var probe = new FileStream(Path.Combine(directory, Path.GetRandomFileName()), FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose);
            return true;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>Whether an earlier swap has left files beside the executable.</summary>
    public static bool HasLeftovers(string exePath) => File.Exists(exePath + PendingSuffix) || File.Exists(exePath + ReplacedSuffix);

    /// <summary>
    /// Deletes the executable that an earlier swap has replaced, and a copy that never got swapped in.
    /// The previous instance is usually still exiting, so this tries again for a while. A later start deletes what is still in use then.
    /// </summary>
    public static async Task DeleteLeftoversAsync(string exePath, Job job)
    {
        var replacedPath = exePath + ReplacedSuffix;

        var canDelete = await job.Run(() =>
        {
            TryDelete(exePath + PendingSuffix);

            // An elevated install has marked the replaced executable for deletion instead
            return File.Exists(replacedPath) && IsDirectoryWritable(Path.GetDirectoryName(exePath)!);
        });

        if (!canDelete)
        {
            return;
        }

        for (var attempt = 0; attempt < DeleteAttempts; attempt++)
        {
            if (await job.Run(() => TryDelete(replacedPath)))
            {
                return;
            }

            await job.Delay(DeleteRetryDelay);
        }
    }

    /// <summary>Marks the replaced executable for deletion, because the next start of the viewer has no administrator rights to delete it.</summary>
    [SupportedOSPlatform("windows10.0.19041")]
    public static void DeleteReplacedAtNextStart(string exePath) => WindowsPlatform.DeleteAtNextStart(exePath + ReplacedSuffix);

    /// <exception cref="InvalidDataException">The hashes differ.</exception>
    public static void VerifyHash(string actualHash, string expectedHash)
    {
        if (!actualHash.Equals(expectedHash, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("The downloaded file does not match the expected hash.");
        }
    }

    /// <summary>
    /// Replaces an executable with a copy of a file. Blocks the thread for seconds when another program holds a file.
    /// Windows allows renaming a running executable, but not deleting or overwriting one.
    /// The new build deletes the old file after the first frame.
    /// </summary>
    /// <param name="exePath">Executable to replace, which can run or be missing.</param>
    /// <param name="sourcePath">File to copy.</param>
    /// <param name="expectedHash">SHA256 hash that the copy must have, or null for any.</param>
    public static void Swap(string exePath, string sourcePath, string? expectedHash) => Swap(exePath, sourcePath, expectedHash, File.Move, SwapRetryDelay);

    /// <inheritdoc cref="Swap(string, string, string)"/>
    /// <param name="move">Method that renames a file, as <see cref="File.Move(string, string)"/>.</param>
    /// <param name="retryDelay">Time between two attempts.</param>
    internal static void Swap(string exePath, string sourcePath, string? expectedHash, Action<string, string> move, TimeSpan retryDelay)
    {
        var replacedPath = exePath + ReplacedSuffix;
        var pendingPath = exePath + PendingSuffix;

        try
        {
            File.Delete(replacedPath);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new IOException("A previous update is still in use, restart the viewer and try again.", e);
        }

        try
        {
            CopyVerified(sourcePath, pendingPath, expectedHash);
            var isReplacing = File.Exists(exePath);

            // Antivirus software often holds a freshly written executable open for a moment while it scans it,
            // so the swap is retried, with the running executable put back in between
            for (var attempt = 1; ; attempt++)
            {
                if (isReplacing)
                {
                    move(exePath, replacedPath);
                }

                try
                {
                    move(pendingPath, exePath);
                    break;
                }
                catch (Exception e)
                {
                    if (isReplacing)
                    {
                        RestoreReplaced(exePath, replacedPath, pendingPath, move, e);
                    }

                    var mayBeInUse = e is IOException or UnauthorizedAccessException;

                    if (!mayBeInUse || attempt == SwapAttempts)
                    {
                        throw;
                    }
                }

                Thread.Sleep(retryDelay);
            }
        }
        catch
        {
            // Without an executable in place, the pending copy is what the user can rename to recover
            if (File.Exists(exePath))
            {
                TryDelete(pendingPath);
            }

            throw;
        }
    }

    /// <summary>
    /// Copies the source next to the executable, where a missing permission shows before the executable is touched.
    /// Unlike a move, a copy takes the permissions of the install folder and drops the Mark of the Web.
    /// Hashes the copy, because anything the user runs can write to the temp folder.
    /// </summary>
    private static void CopyVerified(string sourcePath, string pendingPath, string? expectedHash)
    {
        using var source = File.OpenRead(sourcePath);
        using var file = new FileStream(pendingPath, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16);
        using var destination = new HashingProgressStream(file);

        source.CopyTo(destination);

        if (expectedHash != null)
        {
            VerifyHash(destination.GetHash(), expectedHash);
        }
    }

    private static void RestoreReplaced(string exePath, string replacedPath, string pendingPath, Action<string, string> move, Exception moveError)
    {
        try
        {
            move(replacedPath, exePath);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new IOException($"{moveError.Message} The previous version could not be put back either, rename {pendingPath} to {Path.GetFileName(exePath)} to finish the update.", e);
        }
    }
}
