using System.IO;

namespace ValveResourceFormat.App.Files;

/// <summary>Tells the kind of a package from the path.</summary>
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
}
