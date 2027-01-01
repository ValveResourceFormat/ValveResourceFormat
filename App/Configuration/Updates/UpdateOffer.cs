namespace ValveResourceFormat.App.Configuration;

/// <summary>Latest build of one channel, compared with the running one.</summary>
internal sealed record UpdateOffer
{
    /// <summary>Latest build of the channel, or null for none.</summary>
    public UpdateBuild? Build { get; private init; }

    /// <summary>File to install, or null when there is none that can be verified.</summary>
    public UpdateDownload? Download { get; private init; }

    /// <summary>Whether the user can install the build, which is newer or a switch to the other channel.</summary>
    public bool CanInstall { get; private init; }

    /// <summary>Text of the button that installs the build, or a text such as "Up to date" when <see cref="CanInstall"/> is false.</summary>
    public required string ButtonText { get; init; }

    /// <param name="manifest">Answer of the update server.</param>
    /// <param name="channel">Channel of the offered build.</param>
    /// <param name="current">Running version.</param>
    /// <param name="currentChannel">Channel of the running build.</param>
    public static UpdateOffer Create(UpdateManifest manifest, UpdateChannel channel, Version current, UpdateChannel currentChannel)
    {
        UpdateBuild? build;
        Dictionary<string, UpdateManifest.Asset>? assets;

        if (channel == UpdateChannel.Stable)
        {
            build = UpdateBuild.FromStable(manifest.Stable?.Version);
            assets = manifest.Stable?.Assets;
        }
        else
        {
            build = UpdateBuild.FromDev(manifest.Dev?.BuildNumber ?? 0);
            assets = manifest.Dev?.Assets;
        }

        if (build == null)
        {
            return new UpdateOffer { ButtonText = "Not available" };
        }

        var isNewer = build.IsNewerThan(current);
        var isSwitch = !isNewer && channel != currentChannel;
        var text = "Up to date";

        if (isNewer)
        {
            text = $"Download {build.Text}";
        }
        else if (isSwitch)
        {
            text = channel == UpdateChannel.Stable ? $"Switch to stable {build.Text}" : $"Switch to {build.Text}";
        }

        return new UpdateOffer
        {
            Build = build,
            Download = UpdateDownload.Find(assets),
            CanInstall = isNewer || isSwitch,
            ButtonText = text,
        };
    }
}
