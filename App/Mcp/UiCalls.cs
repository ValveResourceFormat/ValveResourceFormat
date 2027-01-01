#if DEBUG
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.UI.Base;

namespace ValveResourceFormat.App.Mcp;

/// <summary>Access of the tools to the state of the app, which belongs to the UI thread.</summary>
internal static class UiCalls
{
    /// <summary>Longest wait for the UI thread, a viewer or a job.</summary>
    private static readonly TimeSpan CallTimeout = TimeSpan.FromSeconds(60);

    /// <summary>Message after <see cref="CallTimeout"/> for an action whose work goes on after the call.</summary>
    public static readonly string UnendedWorkError = string.Create(CultureInfo.InvariantCulture, $"The work of the action did not end within {CallTimeout.TotalSeconds:F0}s and goes on.");

    /// <summary>
    /// Runs <paramref name="callback"/> on the UI thread.
    /// A cancel or timeout drops a callback that has not started yet.
    /// </summary>
    public static Task<T> OnUi<T>(this Application app, Func<T> callback, CancellationToken cancellationToken, TimeSpan? timeout = null)
        => LimitWait(token => app.UiQueue.Run(callback, token), cancellationToken, timeout);

    /// <summary>
    /// Runs <paramref name="work"/> as a job of the app. A cancel or timeout ends the wait at once, and cancels the job.
    /// Other tools wait for the call, and a network drive can take minutes to answer.
    /// </summary>
    /// <param name="app">App that owns the job.</param>
    /// <param name="title">Description of the work.</param>
    /// <param name="work">Method that awaits everything through the job. The caller gets the errors.</param>
    /// <param name="cancellationToken">Token of the tool.</param>
    public static async Task<T> RunJob<T>(this Application app, string title, Func<Job, Task<T>> work, CancellationToken cancellationToken)
    {
        var result = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        var job = await app.OnUi(() => app.Jobs.Start(title, RunAsync), cancellationToken).ConfigureAwait(false);

        try
        {
            var error = string.Create(CultureInfo.InvariantCulture, $"'{title}' did not end within {CallTimeout.TotalSeconds:F0}s.");
            return await LimitWait(token => result.Task.WaitAsync(token), cancellationToken, error: error).ConfigureAwait(false);
        }
        finally
        {
            // Does nothing once the job has ended
            app.UiQueue.Post(() => job.Cancel());
        }

        async Task RunAsync(Job job)
        {
            try
            {
                result.SetResult(await work(job));
            }
            catch (Exception) when (job.IsCancelled)
            {
                result.SetCanceled(job.Token);
            }
            catch (Exception e)
            {
                result.SetException(e);
            }
        }
    }

    /// <summary>Awaits a call to the UI thread or a viewer, or a job, and fails when that takes too long.</summary>
    /// <param name="call">Callback that starts the call, with the token that ends the wait.</param>
    /// <param name="cancellationToken">Token of the tool.</param>
    /// <param name="timeout">Longest wait, or null for <see cref="CallTimeout"/>.</param>
    /// <param name="error">Message after the longest wait, or null for one about the UI thread.</param>
    public static async Task<T> LimitWait<T>(Func<CancellationToken, Task<T>> call, CancellationToken cancellationToken, TimeSpan? timeout = null, string? error = null)
    {
        var limit = timeout ?? CallTimeout;

        using var abandon = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        abandon.CancelAfter(limit);

        try
        {
            return await call(abandon.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (abandon.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            throw new ToolException(error ?? string.Create(CultureInfo.InvariantCulture, $"The UI thread did not respond within {limit.TotalSeconds:F0}s."));
        }
    }
}
#endif
