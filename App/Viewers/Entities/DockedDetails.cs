using ValveResourceFormat.App.Main;
using ValveResourceFormat.ResourceTypes;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.Viewers;

/// <summary>Panel at the right of a map with the details of one object. Closed until an object is opened. Keeps the last one until another is shown, or until the panel is closed.</summary>
internal sealed class DockedDetails
{
    /// <summary>Largest width at the start, in pixels at 100% scale.</summary>
    private const float LargestStartWidth = 640;

    private readonly EntityDetails Details;

    /// <summary>Whether the panel is open, which shows once the content has loaded.</summary>
    private bool IsOpen;

    /// <summary>Width in pixels at 100% scale, which stays while the panel is closed. 0 before the panel first shows.</summary>
    private float Width;

    /// <summary>Whether the panel takes a part of the split.</summary>
    public bool IsShown => Details.HasContent;

    /// <param name="tab">Tab of the map.</param>
    /// <param name="showEntities">Callback that goes to the entities of a link.</param>
    /// <param name="simulation">Map that plays, or null for a single world node.</param>
    public DockedDetails(Tab tab, Action<IReadOnlyList<EntityLump.Entity>> showEntities, MapSimulation? simulation)
    {
        Details = new EntityDetails(tab, emptyTitle: string.Empty, showEntities, simulation, Close);
    }

    /// <summary>Fills the open panel with an object, also with the same one again.</summary>
    /// <param name="description">Object to show.</param>
    /// <param name="opens">Whether to open a closed panel and move the focus into the table. Otherwise a closed panel stays closed.</param>
    public void Show(ObjectDescription description, bool opens)
    {
        if (!IsOpen && !opens)
        {
            return;
        }

        IsOpen = true;
        Details.Show(description);

        if (opens)
        {
            Details.FocusTable();
        }
    }

    /// <summary>Opens the panel with an object, and leaves the focus where it is.</summary>
    public void Open(ObjectDescription description)
    {
        IsOpen = true;
        Show(description, opens: false);
    }

    private void Close()
    {
        IsOpen = false;
        Details.Clear();
    }

    /// <summary>Builds the panel in front of the rest of a split, or nothing while closed.</summary>
    public void Build(Ui ui)
    {
        if (!IsShown)
        {
            return;
        }

        if (Width == 0)
        {
            Width = Math.Min(LargestStartWidth, ui.GetSplitWidth() / 2);
        }

        using (ui.Panel("Entity details", ref Width))
        {
            Details.Build(ui);
        }
    }
}
