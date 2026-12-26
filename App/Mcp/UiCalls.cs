#if DEBUG
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using ValveResourceFormat.App.Main;

namespace ValveResourceFormat.App.Mcp;

/// <summary>Access of the tools to the state of the app, which belongs to the UI thread.</summary>
internal static class UiCalls
{
    private static readonly TimeSpan UiTimeout = TimeSpan.FromSeconds(60);

    /// <summary>
    /// Runs <paramref name="callback"/> on the UI thread.
    /// A cancel or timeout drops a callback that has not started yet.
    /// </summary>
    public static Task<T> OnUi<T>(this Application app, Func<T> callback, CancellationToken cancellationToken, TimeSpan? timeout = null)
        => LimitWait(token => app.UiQueue.Run(callback, token), cancellationToken, timeout);

    /// <summary>Awaits a call that waits for the UI thread, and fails when the thread does not respond in time.</summary>
    /// <param name="call">Callback that starts the call, with the token that ends the wait.</param>
    /// <param name="cancellationToken">Token of the tool.</param>
    /// <param name="timeout">Longest wait, or null for <see cref="UiTimeout"/>.</param>
    public static async Task<T> LimitWait<T>(Func<CancellationToken, Task<T>> call, CancellationToken cancellationToken, TimeSpan? timeout = null)
    {
        var limit = timeout ?? UiTimeout;

        using var abandon = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        abandon.CancelAfter(limit);

        try
        {
            return await call(abandon.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (abandon.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            throw new ToolException(string.Create(CultureInfo.InvariantCulture, $"The UI thread did not respond within {limit.TotalSeconds:F0}s."));
        }
    }
}
#endif
