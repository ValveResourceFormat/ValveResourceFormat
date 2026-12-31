using System.Threading;
using System.Threading.Tasks;
using ValveResourceFormat.UI.Base;

namespace ValveResourceFormat.App.Platform;

/// <summary>Copies text on the main thread, and retries while another program holds the clipboard.</summary>
/// <param name="mainQueue">Queue of the main thread.</param>
/// <param name="tryCopy">Callback that tries to copy a text once, and returns an error message or null.</param>
internal sealed class AppClipboard(ThreadQueue mainQueue, Func<string, string?> tryCopy)
{
    private const int MaxAttempts = 10;

    private static readonly TimeSpan RetryInterval = TimeSpan.FromMilliseconds(100);

    /// <summary>Newest copy, or null once the copy has ended. Main thread only.</summary>
    private ClipboardCopy? Pending;

    /// <summary>Copies the text from any thread except the main thread, and cancels the retries of an older text.</summary>
    public async Task SetText(string text)
    {
        var copy = new ClipboardCopy(text);

        // Post the copy before the first await, so that copies begin in call order
        var hasEnded = await mainQueue.Run(() =>
        {
            Pending = copy;
            return TryCopy(copy);
        }).ConfigureAwait(false);

        while (!hasEnded)
        {
            await Task.Delay(RetryInterval).ConfigureAwait(false);
            hasEnded = await mainQueue.Run(() => TryCopy(copy)).ConfigureAwait(false);
        }

        await copy.GetResult().ConfigureAwait(false);
    }

    /// <summary>Copies the text on the main thread, and blocks until the copy has ended.</summary>
    public Task SetTextNow(string text)
    {
        var copy = new ClipboardCopy(text);
        Pending = copy;
        Finish();
        return copy.GetResult();
    }

    /// <summary>Blocks the main thread until the newest copy has ended.</summary>
    public void Finish()
    {
        while (Pending != null && !TryCopy(Pending))
        {
            Thread.Sleep(RetryInterval);
        }
    }

    /// <summary>Tries the copy once. Main thread only.</summary>
    /// <returns>Whether the copy has ended, by success, too many attempts or a newer copy.</returns>
    private bool TryCopy(ClipboardCopy copy)
    {
        if (copy != Pending)
        {
            return true;
        }

        copy.Attempts++;
        var error = tryCopy(copy.Text);

        if (error != null && copy.Attempts < MaxAttempts)
        {
            return false;
        }

        if (error != null)
        {
            copy.Error = $"Error after copying to clipboard: {error}";
            Log.Warn(nameof(AppClipboard), copy.Error);
        }

        Pending = null;
        return true;
    }
}
