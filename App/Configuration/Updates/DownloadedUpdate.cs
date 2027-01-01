using ValveResourceFormat.UI.Base;

namespace ValveResourceFormat.App.Configuration;

/// <summary>Downloaded file of a build, which is deleted with this object.</summary>
/// <param name="Build">Build in the file.</param>
/// <param name="Path">Path of the file.</param>
/// <param name="Sha256">Hash that the file must have.</param>
internal sealed record DownloadedUpdate(UpdateBuild Build, string Path, string Sha256) : IDisposable
{
    public void Dispose()
    {
        if (!ExecutableSwap.TryDelete(Path))
        {
            Log.Warn(nameof(DownloadedUpdate), $"Could not delete \"{Path}\"");
        }
    }
}
