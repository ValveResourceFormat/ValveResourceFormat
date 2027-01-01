namespace ValveResourceFormat.App.PackageBrowser;

/// <summary>Folders and searches that a package has shown, for Back and Forward.</summary>
internal sealed class PackageHistory
{
    /// <summary>Steps from the oldest to the newest, without two of the same place behind each other.</summary>
    private readonly List<PackageVisit> Visits = [];

    /// <summary>Index of the current step, or -1 before the first one.</summary>
    private int Current = -1;

    /// <summary>Step that the user is at. Only after the first <see cref="Add"/>.</summary>
    public PackageVisit CurrentVisit => Visits[Current];

    public bool CanGoBack => Current > 0;

    public bool CanGoForward => Current < Visits.Count - 1;

    /// <summary>Adds a step after the current one, and drops those ahead. At the same place, nothing changes.</summary>
    /// <returns>New step, or the current one at the same place.</returns>
    public PackageVisit Add(PackageVisit visit)
    {
        if (Current >= 0 && Visits[Current].IsSamePlace(visit))
        {
            return Visits[Current];
        }

        Current++;
        Visits.RemoveRange(Current, Visits.Count - Current);
        Visits.Add(visit);
        return visit;
    }

    /// <summary>Goes to the step before. Only while <see cref="CanGoBack"/>.</summary>
    public PackageVisit GoBack()
    {
        Current--;
        return Visits[Current];
    }

    /// <summary>Goes to the step after. Only while <see cref="CanGoForward"/>.</summary>
    public PackageVisit GoForward()
    {
        Current++;
        return Visits[Current];
    }

    /// <summary>Finds the newest step of a folder, or null.</summary>
    public PackageVisit? FindLast(PackageFolder folder) => Visits.FindLast(visit => visit.Folder == folder);
}
