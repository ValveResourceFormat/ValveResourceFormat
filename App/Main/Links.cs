using System.ComponentModel;
using ValveResourceFormat.UI.Base;

namespace ValveResourceFormat.App.Main;

/// <summary>Web pages that the app opens in the browser.</summary>
internal static class Links
{
    public const string DiscordUrl = "https://discord.gg/s9QQ7Wg7r4";
    public const string GitHubUrl = "https://github.com/ValveResourceFormat/ValveResourceFormat";
    public const string IssuesUrl = "https://github.com/ValveResourceFormat/ValveResourceFormat/issues";
    public const string ReleaseNotesUrl = "https://s2v.app/release/";
    public const string ReportingGuideUrl = "https://s2v.app/ValveResourceFormat/guides/reporting-issues";
    public const string WebsiteUrl = "https://s2v.app/";

    /// <summary>Form to report a bug. Further parameters fill in the fields with the same ids.</summary>
    public const string NewIssueUrl = "https://github.com/ValveResourceFormat/ValveResourceFormat/issues/new?template=bug_report.yml";

    /// <summary>Opens a complete <c>https</c> address in the background. Any other address and a failure are only logged.</summary>
    public static void OpenUrl(Application app, string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
        {
            Log.Error(nameof(Links), $"Refusing to open \"{url}\".");
            return;
        }

        app.Jobs.Start("Open link", job => job.Run(() =>
        {
            try
            {
                app.Platform.OpenUrl(uri.AbsoluteUri);
            }
            catch (Win32Exception e)
            {
                Log.Error(nameof(Links), $"Failed to open \"{url}\": {e.Message}");
            }
        }));
    }
}
