using System.Threading.Tasks;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.Main;

/// <summary>Button that copies a text, and says so for a moment.</summary>
/// <param name="app">App that copies the text.</param>
/// <param name="jobs">Owner of the background work of the tab.</param>
/// <param name="name">Text of the button.</param>
/// <param name="accessKey">Letter in upper case that presses the button together with Alt, or null.</param>
/// <param name="createText">Creates the text to copy.</param>
internal sealed class CopyButton(Application app, JobOwner jobs, string name, char? accessKey, Func<string> createText)
{
    /// <summary>Time for which the button says that the text was copied.</summary>
    private static readonly TimeSpan CopiedTime = TimeSpan.FromSeconds(2);

    /// <summary>Whether the text was copied since the last build.</summary>
    private bool HasCopied;

    /// <summary>Time until which the button says that the text was copied, or null.</summary>
    private TimeSpan? CopiedUntil;

    public void Build(Ui ui)
    {
        var text = name;
        var usedKey = accessKey;

        if (HasCopied)
        {
            HasCopied = false;
            CopiedUntil = ui.Time + CopiedTime;
        }

        if (CopiedUntil is { } end && ui.Time < end)
        {
            text = "Copied!";
            usedKey = null;
            ui.WakeAt(end);
        }

        if (ui.Button(text, accessKey: usedKey, widestText: name))
        {
            CopiedUntil = null;
            jobs.Start(name, CopyAsync);
        }
    }

    private async Task CopyAsync(Job job)
    {
        await job.Wait(app.Platform.SetClipboardText(createText()));
        HasCopied = true;
    }
}
