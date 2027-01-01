using System.Threading.Tasks;
using ValveResourceFormat.UI.Base;

namespace ValveResourceFormat.UI.Core;

/// <summary>Dialog with an answer, which is null after a cancel.</summary>
/// <typeparam name="T">Type of the answer. A value type has to be nullable.</typeparam>
public abstract class Dialog<T> : Dialog
{
    // The code after the answer must not run in the middle of a build
    private readonly TaskCompletionSource<T?> Answer = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <param name="title">Text in the title of the dialog.</param>
    protected Dialog(string title) : base(title)
    {
        if (default(T) != null)
        {
            throw new InvalidOperationException($"A cancel would give the answer {default(T)}. Use {typeof(T).Name}? for the answer.");
        }
    }

    /// <summary>Closes the dialog with an answer.</summary>
    protected void Close(T answer)
    {
        IsClosed = true;
        Answer.TrySetResult(answer);
    }

    public override void Cancel()
    {
        IsClosed = true;
        Page.DropsLastChange = true;
        Answer.TrySetResult(default);
    }

    private protected override void Fail(Exception error)
    {
        IsClosed = true;
        Page.DropsLastChange = true;

        if (!Answer.TrySetException(error))
        {
            // Nobody waits for the dialog any more
            Log.Error(nameof(Dialog), $"Failed on \"{Title}\": {error}");
        }
    }

    /// <summary>
    /// Shows the dialog, and waits for the answer. A cancelled job closes the dialog.
    /// An open dialog has to close first, except for its own jobs and for <see cref="UiWindow.UrgentJobs"/>.
    /// </summary>
    /// <param name="window">Window that shows the dialog.</param>
    /// <param name="job">Job that waits for the answer.</param>
    /// <returns>Answer, or null after a cancel. The task fails with an error of the dialog.</returns>
    public Task<T?> Ask(UiWindow window, Job job) => Ask(window.Layers, job);

    /// <inheritdoc cref="Ask(UiWindow, Job)"/>
    internal async Task<T?> Ask(Layers layers, Job job)
    {
        job.ThrowIfCancelled();

        Job = job;
        Jobs = job.Owner.CreateSimilar();
        layers.Add(this);
        job.IsAsking = true;

        try
        {
            return await job.Wait(Answer.Task);
        }
        finally
        {
            job.IsAsking = false;

            if (!IsClosed)
            {
                Cancel();
            }

            await Jobs.CloseAsync();
        }
    }
}
