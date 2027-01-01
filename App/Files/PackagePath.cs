using System.IO;

namespace ValveResourceFormat.App.Files;

/// <summary>Tells the kind of a package from the path, and compares paths.</summary>
internal static class PackagePath
{
    /// <summary>Whether a file is a package, or a numbered part of one.</summary>
    /// <param name="path">Path or name of the file.</param>
    public static bool IsPackage(ReadOnlySpan<char> path) => path.EndsWith(".vpk", StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether a package has compiled shaders.</summary>
    /// <param name="path">Path with forward slashes, on disk or below the folder of the game.</param>
    public static bool HasShaders(string path) => Path.GetFileName(path).StartsWith("shaders_", StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether a package is in a folder with maps.</summary>
    /// <inheritdoc cref="HasShaders"/>
    public static bool IsMap(string path) => path.Contains("/maps/", StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether two paths lead to the same file on disk. Ignores the case on Windows only. False for a link or a name without a folder.</summary>
    public static bool IsSameFile(string path, string otherPath)
    {
        if (!Path.IsPathRooted(path) || !Path.IsPathRooted(otherPath))
        {
            return false;
        }

        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        return Path.GetFullPath(path).Equals(Path.GetFullPath(otherPath), comparison);
    }
}
