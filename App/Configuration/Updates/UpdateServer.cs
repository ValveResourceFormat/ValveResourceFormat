using System.Net.Http;
using System.Net.Http.Json;
using System.Threading;
using System.Threading.Tasks;

namespace ValveResourceFormat.App.Configuration;

/// <summary>Requests to the update server.</summary>
internal static class UpdateServer
{
    private const string ManifestUrl = "https://update.s2v.app/v1/latest.json";

    private static readonly HttpClient Client = CreateClient();

    /// <summary>Client for the download of an update, which can take long on a slow connection. The user cancels one that hangs.</summary>
    public static HttpClient DownloadClient { get; } = CreateDownloadClient();

    /// <summary>Creates a client whose requests tell only the version of the app.</summary>
    private static HttpClient CreateClient()
    {
        // Cookies would let a server recognize the app
#pragma warning disable CA2000 // The client owns the handler
        var client = new HttpClient(new SocketsHttpHandler { UseCookies = false });
#pragma warning restore CA2000
        client.DefaultRequestHeaders.Add("User-Agent", $"Source2Viewer/{AppInfo.ProductVersion} (+https://s2v.app/)");
        return client;
    }

    private static HttpClient CreateDownloadClient()
    {
        var client = CreateClient();
        client.Timeout = Timeout.InfiniteTimeSpan;
        return client;
    }

    /// <summary>Asks for the latest builds. Call on the thread pool, because setting up the first request takes long.</summary>
    /// <returns>Answer of the server, or null for an empty one.</returns>
    public static Task<UpdateManifest?> GetManifestAsync(CancellationToken cancellationToken)
        => Client.GetFromJsonAsync(new Uri(ManifestUrl), UpdateManifestContext.Default.UpdateManifest, cancellationToken);
}
