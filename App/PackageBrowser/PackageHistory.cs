using System.Linq;
using ValvePak;

namespace ValveResourceFormat.App.PackageBrowser;

/// <summary>Folders and searches that a package has shown, for Back and Forward.</summary>
internal sealed class PackageHistory
{
    /// <summary>Steps from the oldest to the newest.</summary>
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

    /// <summary>Drops the steps beside the current one at the same place, after a change of the current one.</summary>
    public void DropEqualSteps()
    {
        if (CanGoForward && Visits[Current + 1].IsSamePlace(CurrentVisit))
        {
            Visits.RemoveAt(Current + 1);
        }

        if (CanGoBack && Visits[Current - 1].IsSamePlace(CurrentVisit))
        {
            Current--;
            Visits.RemoveAt(Current);
        }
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

    /// <summary>
    /// Drops the steps of removed folders in both directions, and moves the focus of the others to replaced files. Removed files must not stay in memory.
    /// The closest step left before the current one takes its place. The first step, the top folder, always stays.
    /// </summary>
    /// <param name="replaced">New row for the row of each replaced file.</param>
    /// <param name="removed">Files that were removed without a new one.</param>
    public void FollowChange(Dictionary<PackageItem, PackageItem> replaced, HashSet<PackageEntry> removed)
    {
        var removedBefore = Visits.Take(Current + 1).Count(IsRemoved);
        Visits.RemoveAll(IsRemoved);
        Current -= removedBefore;

        foreach (var visit in Visits)
        {
            var focused = visit.Place.Focused;

            if (focused.File != null && removed.Contains(focused.File))
            {
                visit.Place = visit.Place with { Focused = default };
            }
            else if (replaced.TryGetValue(focused, out var row))
            {
                visit.Place = visit.Place with { Focused = row };
            }
        }

        static bool IsRemoved(PackageVisit visit) => visit.Folder is { IsRemoved: true };
    }

    /// <summary>Finds the newest step of a folder, or null.</summary>
    public PackageVisit? FindLast(PackageFolder folder) => Visits.FindLast(visit => visit.Folder == folder);
}
