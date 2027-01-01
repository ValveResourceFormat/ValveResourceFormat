namespace ValveResourceFormat.App.Platform;

/// <summary><c>file://</c> addresses of files on this computer, which the programs of Linux desktops exchange.</summary>
internal static class FileUri
{
    private const string Scheme = "file://";

    /// <summary>Converts a full path. All characters with a meaning are escaped, such as the comma in an argument of <c>dbus-send</c>.</summary>
    public static string FromPath(string path) => Scheme + Uri.EscapeDataString(path).Replace("%2F", "/", StringComparison.Ordinal);

    /// <summary>Converts an address to the path, and returns any other argument as it is.</summary>
    public static string ToPath(string arg)
    {
        if (arg.StartsWith(Scheme, StringComparison.Ordinal) && Uri.TryCreate(arg, UriKind.Absolute, out var uri))
        {
            return uri.LocalPath;
        }

        return arg;
    }
}
