#if DEBUG
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Threading;
using System.Threading.Tasks;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.App.Shell;

namespace ValveResourceFormat.App.Mcp;

/// <summary>Tools for the window as a whole.</summary>
internal sealed class WindowTools(Application app, UiThread uiThread)
{
    [Tool("Capture the whole window without the frame of the system, also while it is hidden behind others or minimized. Returns a downscaled JPEG. 'path' also writes the full resolution PNG.")]
    private async Task<object> ScreenshotWindow(
        [Description("Absolute path of a .png file for the full resolution capture.")] string? path = null,
        [Description("Shrink factor, applied to the PNG and the JPEG.")][Range(0.01d, 1d)] float scale = 1f,
        CancellationToken cancellationToken = default)
    {
        ImageTools.RequireAbsolute(path, nameof(path));

        using var captured = await app.OnUi(uiThread.ReadWindowPixels, cancellationToken).ConfigureAwait(false);
        using var scaled = scale < 1f ? ImageTools.Shrink(captured, scale) : null;

        return await ImageTools.CreateReply(scaled ?? captured, path, cancellationToken).ConfigureAwait(false);
    }
}
#endif
