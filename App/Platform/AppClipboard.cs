using System.Threading;
using System.Threading.Tasks;
using Source2Viewer.UI.Base;

namespace Source2Viewer.Platform;

/// <summary>Copies text on the main thread, and tries again while another program holds the clipboard.</summary>
/// <param name="mainQueue">Work for the main thread.</param>
/// <param name="tryCopy">Method that tries once to copy a text, and returns why that failed, or null.</param>
internal sealed class AppClipboard(ThreadQueue mainQueue, Func<string, string?> tryCopy)
{
    private const int MaxAttempts = 10;

    private static readonly TimeSpan RetryInterval = TimeSpan.FromMilliseconds(100);

    /// <summary>The newest copy, or null once it has ended. Belongs to the main thread.</summary>
    private ClipboardCopy? Pending;

    /// <summary>Copies the text from any thread but the main one. It ends the tries of an older text.</summary>
    public async Task SetText(string text)
    {
        var copy = new ClipboardCopy(text);

        // Post the copy before this method returns, so copies begin in the order of their calls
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
    }

    /// <summary>Copies the text on the main thread, and holds it until that has ended.</summary>
    public void SetTextNow(string text)
    {
        Pending = new ClipboardCopy(text);
        Finish();
    }

    /// <summary>Holds the main thread until the newest copy has ended.</summary>
    public void Finish()
    {
        while (Pending != null && !TryCopy(Pending))
        {
            Thread.Sleep(RetryInterval);
        }
    }

    /// <summary>Tries the copy once more. Call on the main thread.</summary>
    /// <returns>Whether the copy has ended: it worked, failed too often, or a newer one took its place.</returns>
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
            Log.Warn(nameof(AppClipboard), $"Error after copying to clipboard: {error}");
        }

        Pending = null;
        return true;
    }
}
