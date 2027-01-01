using System.Threading.Tasks;
using ValvePak;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.UI.Base;

namespace ValveResourceFormat.App.PackageBrowser;

/// <summary>Verifies the hashes, the checksums and the signature of a package.</summary>
internal static class PackageVerification
{
    private const string Title = "Verifying package…";

    /// <summary>Passes the steps of <see cref="Package.Verify"/> on to the progress of a task.</summary>
    private sealed class StepProgress(WorkProgress progress) : IProgress<(int Step, int StepCount, string Message)>
    {
        public void Report((int Step, int StepCount, string Message) value)
        {
            progress.SetTotal(value.StepCount);
            progress.Report(value.Step);
            progress.Report(value.Message);
        }
    }

    /// <summary>Starts a task that verifies the package of a tab, and goes on after the tab has closed. Does nothing for a package without files.</summary>
    public static void Start(Tab tab)
    {
        if (tab.Context!.CurrentPackage!.Entries is { Count: > 0 })
        {
            tab.App.StartTask(Title, path: null, tab.Context, VerifyAsync);
        }
    }

    private static async Task VerifyAsync(AppTask task, Job job)
    {
        var package = task.Context!.CurrentPackage!;
        task.Progress.Report(Title);
        await job.RunLong(() => package.Verify(new StepProgress(task.Progress), job.Token));

        task.Result = "Successfully verified package contents.";

        if (!package.IsSigned)
        {
            task.Result += " This package is not signed.";
        }
    }
}
