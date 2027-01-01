using System.Globalization;
using System.Linq;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.PackageBrowser;

/// <summary>Path of the folder that a package shows, or the number of results and the folder that limits them.</summary>
/// <param name="view">View of the package, which goes where the user chooses.</param>
/// <param name="files">Files that show below.</param>
internal sealed class PathBar(PackageView view, PackageFiles files)
{
    /// <summary>Folders from the top one to the one of the path. Null makes the next build create the names.</summary>
    private PackageFolder[]? Folders;

    /// <summary>Name of each folder in <see cref="Folders"/>.</summary>
    private string[] Names = [];

    private string Path = string.Empty;

    /// <summary>Number of results in <see cref="ResultText"/>.</summary>
    private int ResultCount;

    /// <summary>Files that were left out of the results, or an empty text for a complete search.</summary>
    private string ResultNote = string.Empty;

    /// <summary>Text in front of the folder, such as "12 results in". Null makes the next build create it.</summary>
    private string? ResultText;

    /// <summary>Whether the path shows as a text field, where the user can be typing.</summary>
    public bool IsEditing { get; private set; }

    /// <summary>Takes over what a search has left out.</summary>
    /// <param name="notSearched">Number of files that could not be searched.</param>
    /// <param name="isCancelled">Whether the user has stopped the search.</param>
    public void SetResult(int notSearched, bool isCancelled)
    {
        ResultNote = string.Empty;
        ResultText = null;

        if (notSearched > 0)
        {
            ResultNote = string.Create(CultureInfo.InvariantCulture, $", {notSearched:N0} not searched");
        }

        if (isCancelled)
        {
            ResultNote += ", cancelled";
        }
    }

    /// <summary>Takes over the names of the folders after a change of the package.</summary>
    public void FollowChange() => Folders = null;

    public void Build(Ui ui)
    {
        UpdateFolders();
        string? lead = null;
        string? crossName = null;

        if (view.ShowsResults)
        {
            UpdateResultText();
            lead = ResultText;
            crossName = view.PathFolder.IsPackage ? null : "Search the whole package";
        }

        var result = ui.PathField("Path", Names, Path, lead, crossName);
        IsEditing = result.IsEditing;

        if (result.Entered is { } path)
        {
            view.EnterPath(path);
        }

        if (result.IsCrossPressed)
        {
            view.SearchBar.LimitTo(folder: null);
        }

        if (result.Name is { } index)
        {
            Choose(Folders![index]);
        }
    }

    /// <summary>Goes to a folder of the path, or searches there.</summary>
    private void Choose(PackageFolder folder)
    {
        if (view.ShowsResults)
        {
            view.SearchBar.LimitTo(folder);
        }
        else
        {
            view.ReturnTo(folder);
        }
    }

    private void UpdateFolders()
    {
        var folder = view.PathFolder;

        if (Folders != null && Folders[^1] == folder)
        {
            return;
        }

        Folders = [.. folder.GetFolders()];
        Names = [.. Folders.Select(static folder => folder.Name)];
        Path = new PackageItem(folder).GetPath();
    }

    private void UpdateResultText()
    {
        var count = files.ItemCount;

        if (ResultText != null && count == ResultCount)
        {
            return;
        }

        var noun = count == 1 ? "result" : "results";
        ResultCount = count;
        ResultText = string.Create(CultureInfo.InvariantCulture, $"{count:N0} {noun}{ResultNote} in");
    }
}
