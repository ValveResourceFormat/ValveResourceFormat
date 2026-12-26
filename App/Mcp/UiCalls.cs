#if DEBUG
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using Source2Viewer.Main;

namespace Source2Viewer.Mcp;

/// <summary>Access of the tools to the state of the app, which belongs to the UI thread.</summary>
internal static class UiCalls
{
    private static readonly TimeSpan UiTimeout = TimeSpan.FromSeconds(60);

    /// <summary>
    /// Runs <paramref name="callback"/> on the UI thread.
    /// A cancel or timeout drops a callback that has not started yet.
    /// </summary>
    public static async Task<T> OnUi<T>(this App app, Func<T> callback, CancellationToken cancellationToken, TimeSpan? timeout = null)
    {
        var limit = timeout ?? UiTimeout;

        using var abandon = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        abandon.CancelAfter(limit);

        try
        {
            return await app.UiQueue.Run(callback, abandon.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (abandon.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            throw new ToolException(string.Create(CultureInfo.InvariantCulture, $"The UI thread did not respond within {limit.TotalSeconds:F0}s."));
        }
    }
}
#endif
