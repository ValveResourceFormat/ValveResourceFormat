using System.Threading;
using System.Threading.Tasks;
using SkiaSharp;
using ValveResourceFormat.UI.Base;

namespace ValveResourceFormat.App.Platform;

/// <summary>Copies texts and pictures and reads text on the main thread, and retries while another program holds the clipboard.</summary>
/// <param name="mainQueue">Queue of the main thread.</param>
/// <param name="tryCopy">Callback that tries to copy a text once, and returns an error message or null.</param>
/// <param name="tryRead">Callback that tries to read the text once, and returns the text, or an error message.</param>
internal sealed class AppClipboard(ThreadQueue mainQueue, Func<string, string?> tryCopy, Func<(string Text, string? Error)> tryRead)
{
    private const int MaxAttempts = 10;

    private static readonly TimeSpan RetryInterval = TimeSpan.FromMilliseconds(100);

    /// <summary>Number of copies that have begun. Any thread.</summary>
    private int BegunCount;

    /// <summary>Highest number of a copy that was ready. Main thread only.</summary>
    private int NewestNumber;

    /// <summary>Newest copy, or null once the copy has ended. Main thread only.</summary>
    private ClipboardCopy? Pending;

    /// <summary>Gets the number of a new copy, higher than all before. Any thread.</summary>
    private int Begin() => Interlocked.Increment(ref BegunCount);

    /// <summary>Copies the text from any thread except the main thread, and cancels the retries of an older copy.</summary>
    public Task SetText(string text) => Copy(new ClipboardCopy(Begin(), () => tryCopy(text)));

    /// <summary>Encodes a picture on the calling thread or the thread pool, and copies as <see cref="SetText"/>. A newer copy that is ready first wins.</summary>
    /// <param name="readPicture">Callback that reads the picture.</param>
    /// <param name="encode">Callback that encodes the picture, and returns the one that tries the copy once.</param>
    public async Task SetPicture(Func<Task<SKBitmap>> readPicture, Func<SKBitmap, Func<string?>> encode)
    {
        // First, because the user can copy something else until the picture is encoded
        var number = Begin();

        using var picture = await readPicture().ConfigureAwait(false);
        await Copy(new ClipboardCopy(number, encode(picture))).ConfigureAwait(false);
    }

    private async Task Copy(ClipboardCopy copy)
    {
        // Post the copy before the first await, so that copies begin in call order
        var hasEnded = await mainQueue.Run(() =>
        {
            Replace(copy);
            return TryCopy(copy);
        }).ConfigureAwait(false);

        while (!hasEnded)
        {
            await Task.Delay(RetryInterval).ConfigureAwait(false);
            hasEnded = await mainQueue.Run(() => TryCopy(copy)).ConfigureAwait(false);
        }

        await copy.GetResult().ConfigureAwait(false);
    }

    /// <summary>Reads the text from any thread except the main thread.</summary>
    /// <exception cref="InvalidOperationException">Another program has held the clipboard all the time.</exception>
    public async Task<string> GetText()
    {
        var (text, error) = await mainQueue.Run(tryRead).ConfigureAwait(false);

        for (var attempt = 1; error != null && attempt < MaxAttempts; attempt++)
        {
            await Task.Delay(RetryInterval).ConfigureAwait(false);
            (text, error) = await mainQueue.Run(tryRead).ConfigureAwait(false);
        }

        return error == null ? text : throw new InvalidOperationException($"Error after reading the clipboard: {error}");
    }

    /// <summary>Copies the text on the main thread, and blocks until the copy has ended.</summary>
    public Task SetTextNow(string text)
    {
        var copy = new ClipboardCopy(Begin(), () => tryCopy(text));
        Replace(copy);
        Finish();
        return copy.GetResult();
    }

    /// <summary>Makes a copy the <see cref="Pending"/> one, unless a newer copy was ready before.</summary>
    private void Replace(ClipboardCopy copy)
    {
        if (copy.Number > NewestNumber)
        {
            NewestNumber = copy.Number;
            Pending = copy;
        }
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
        var error = copy.TryCopy();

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
