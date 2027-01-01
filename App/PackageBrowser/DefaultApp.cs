using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using ValvePak;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.IO;
using ValveResourceFormat.UI.Base;

namespace ValveResourceFormat.App.PackageBrowser;

/// <summary>Opens files of a package in other programs, which read copies in the folder for temporary files.</summary>
internal static class DefaultApp
{
    /// <summary>Largest number of files that open without a question.</summary>
    private const int LargestCountWithoutQuestion = 5;

    /// <summary>Lets one copy be written at a time, because two jobs can write the same path.</summary>
    private static readonly Lock WriteLock = new();

    /// <summary>Opens files of the package one after the other, each in the default app for its type. Goes on after a file that fails.</summary>
    /// <param name="tab">Tab of the package, which shows the dialogs. Files that are left when the tab closes don't open.</param>
    /// <param name="files">Files of the package.</param>
    public static void Open(Tab tab, PackageEntry[] files) => tab.Jobs.Start("Open with default app", job => OpenAsync(tab, files, job));

    private static async Task OpenAsync(Tab tab, PackageEntry[] files, Job job)
    {
        if (files.Length > LargestCountWithoutQuestion && !await ConfirmAsync(tab.App, files.Length, job))
        {
            return;
        }

        var context = tab.Context!;

        foreach (var file in files)
        {
            try
            {
                await job.RunLong(() =>
                {
                    var path = WriteTemporaryFile(context.CurrentPackage!, file);

                    // The tab can have closed while a large file was written
                    job.Token.ThrowIfCancellationRequested();
                    tab.App.Platform.OpenWithDefaultApp(path);
                });
            }
            catch (Exception e) when (!job.IsCancelled)
            {
                ErrorReport.ShowError(tab.App, e, tab.Jobs, VpkLink.Append(context.GetVpkLink(), file.GetFullPath()));
            }
        }
    }

    private static async Task<bool> ConfirmAsync(Application app, int count, Job job)
    {
        const string Title = "Trying to open many files in the default app";
        var message = string.Create(CultureInfo.InvariantCulture, $"You are trying to open {count} files in the default app for each of these files, are you sure you want to continue?");

        var question = new ConfirmDialog(MessageIcon.Question, Title, message, "Open", isDestructive: false);
        return await question.Ask(app.Windows[0].Content, job) != null;
    }

    /// <summary>Writes a file of the package to the folder for temporary files, over the copy of an earlier call.</summary>
    /// <returns>Full path of the copy.</returns>
    private static string WriteTemporaryFile(Package package, PackageEntry file)
    {
        package.ReadEntry(file, out var data, validateCrc: file.CRC32 > 0);

        var path = Path.Join(Path.GetTempPath(), GetTemporaryFileName(package.FileName!, file.GetFileName()));

        lock (WriteLock)
        {
            File.WriteAllBytes(path, data);
        }

        return path;
    }

    /// <summary>
    /// Creates the name of a temporary file without folders. An untrusted package can have names such as <c>..\..\a.exe</c>.
    /// </summary>
    /// <param name="packageName">Name or path of the package.</param>
    /// <param name="fileName">Name of the file, which can contain separators.</param>
    internal static string GetTemporaryFileName(string packageName, string fileName)
    {
        var name = $"Source 2 Viewer - {RemoveFolders(packageName)} - {RemoveFolders(fileName)}";

        // On Windows, a colon would write to a stream of another file
        foreach (var invalid in Path.GetInvalidFileNameChars())
        {
            name = name.Replace(invalid, '_');
        }

        // Windows writes a file without the dots and spaces at the end of the name
        return name.TrimEnd('.', ' ');
    }

    /// <summary>Cuts a name after the last <c>/</c> or <c>\</c>, on every system.</summary>
    private static ReadOnlySpan<char> RemoveFolders(string name) => name.AsSpan(name.LastIndexOfAny(['/', '\\']) + 1);
}
