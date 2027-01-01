using ValvePak;

namespace ValveResourceFormat.App.Files;

/// <summary>Place of a file from <see cref="VrfGuiContext.FindFileWithContext"/>, either on disk or in a package.</summary>
/// <param name="Context">Context that has found the file.</param>
/// <param name="PathOnDisk">Path of a file on disk, or null.</param>
/// <param name="Package">Package with the file, which <paramref name="Context"/> has opened or mounted, or null for a file on disk.</param>
/// <param name="Entry">Entry of the file in <paramref name="Package"/>, or null for a file on disk.</param>
internal sealed record FoundFile(VrfGuiContext Context, string? PathOnDisk, Package? Package, PackageEntry? Entry);
