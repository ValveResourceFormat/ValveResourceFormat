#if DEBUG
using System.Globalization;
using System.IO;
using System.Runtime.CompilerServices;

namespace ValveResourceFormat.UI.Core;

/// <summary>Source line of the call that built a control or container.</summary>
/// <param name="File">Path of the source file from the compiler.</param>
/// <param name="Line">Line of the call.</param>
public readonly record struct SourceLine(string File, int Line)
{
    /// <summary>Folder of the repository at the time of the build, with a separator at the end.</summary>
    private static readonly string Repository = GetRepository();

    /// <summary>Gets the path in the repository and the line, such as "App/Shell/MainPage.cs:57".</summary>
    public override string ToString()
    {
        var path = File.StartsWith(Repository, StringComparison.OrdinalIgnoreCase) ? File[Repository.Length..] : File;
        return string.Create(CultureInfo.InvariantCulture, $"{path.Replace('\\', '/')}:{Line}");
    }

    private static string GetRepository([CallerFilePath] string file = "") => Path.GetFullPath(Path.Combine(file, "../../../../"));
}
#endif
