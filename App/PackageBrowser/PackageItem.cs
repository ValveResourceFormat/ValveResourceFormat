using System.Runtime.CompilerServices;
using ValvePak;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.App.PackageBrowser;

/// <summary>Folder or file of a package, for a row.</summary>
internal readonly record struct PackageItem
{
    /// <summary><see cref="PackageEntry.TypeName"/> of a file without an extension.</summary>
    private const string NoExtension = " ";

    /// <summary>Folder, or null for a file.</summary>
    public PackageFolder? Folder { get; }

    /// <summary>File, or null for a folder.</summary>
    public PackageEntry? File { get; }

    /// <summary>Whether the row leads from another folder up to <see cref="Folder"/>, as "..".</summary>
    public bool IsParent { get; }

    /// <summary>Size in bytes, for a folder with everything inside.</summary>
    public long Size => File?.TotalLength ?? Folder!.TotalSize;

    /// <summary>Extension of a file as stored in the package. Empty for a folder.</summary>
    public string Type => File?.TypeName ?? string.Empty;

    public Icon Icon
    {
        get
        {
            if (File != null)
            {
                return AppIcons.ForExtension(File.TypeName);
            }

            if (IsParent)
            {
                return AppIcons.Icons["FolderUp"];
            }

            if (Folder!.HoldsRecoveredFiles)
            {
                return AppIcons.Icons["Recover"];
            }

            return Folder.IsPackage ? AppIcons.ForExtension("vpk") : AppIcons.Icons["Folder"];
        }
    }

    public PackageItem(PackageFolder folder, bool isParent = false)
    {
        Folder = folder;
        IsParent = isParent;
    }

    public PackageItem(PackageEntry file)
    {
        File = file;
    }

    /// <summary>Gets the path in the package, with a separator at the end of a folder. Empty for a top folder.</summary>
    public string GetPath()
    {
        if (File != null)
        {
            return File.GetFullPath();
        }

        return Folder!.Parent == null ? string.Empty : $"{Folder.GetPath()}{Package.DirectorySeparatorChar}";
    }

    /// <summary>Appends the name, with the extension of a file.</summary>
    public void AppendName(ref DefaultInterpolatedStringHandler text)
    {
        if (File != null)
        {
            // The same as GetFileName, which creates a string
            text.AppendLiteral(File.FileName);

            if (File.TypeName != NoExtension)
            {
                text.AppendLiteral(".");
                text.AppendLiteral(File.TypeName);
            }

            return;
        }

        if (IsParent)
        {
            text.AppendLiteral("..");

            if (Folder!.Parent == null)
            {
                return;
            }

            text.AppendLiteral(" ");
        }

        text.AppendLiteral(Folder!.Name);
    }
}
