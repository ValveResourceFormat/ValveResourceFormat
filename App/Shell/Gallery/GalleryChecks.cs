#if DEBUG
using System.Collections.Immutable;
using System.Linq;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.Shell;

/// <summary>Trees and lists with check boxes, in <see cref="GalleryLists"/> and in the sidebar of <see cref="GalleryViewerView"/>.</summary>
internal sealed class GalleryChecks
{
    private static readonly string[] AttachmentNames = ["eyes", "a_name_that_is_too_long_for_the_width_of_the_sidebar", "weapon_hand_r"];

    /// <summary>Checked rows of all trees and lists in one set.</summary>
    private readonly IValue<ImmutableHashSet<string>> CheckedRows;

    /// <summary>Callback that checks or unchecks an item of a tree with everything below.</summary>
    private readonly Action<CheckItems, string, bool> Check;

    private readonly CheckRows LayerRows;

    private readonly CheckRows VisGroupRows;

    private readonly CheckRows CollisionRows;

    private readonly CheckRows OddRows;

    private readonly CheckRows AttachmentRows = new(new CheckItems(AttachmentNames));

    private readonly CheckRows ConversionRows = new(new CheckItems(Enumerable.Range(1, 10).Select(static number => $"Conversion {number}")));

    private readonly CheckRows FilterRows = new(new CheckItems(Enumerable.Range(1, 30).Select(static number => $"Node with a long name {number}")));

    private readonly CheckRows NoRows = new(new CheckItems([]));

    /// <param name="checkedRows">Value that gets the checked rows of all trees and lists.</param>
    /// <param name="check">Callback that checks or unchecks an item of a tree with everything below.</param>
    public GalleryChecks(IValue<ImmutableHashSet<string>> checkedRows, Action<CheckItems, string, bool> check)
    {
        CheckedRows = checkedRows;
        Check = check;

        var layers = new CheckItems(
        [
            "world_layer_base", "Visibility clusters", "Navigation/Mesh (player)",
            "Entities", "Entities/Editor only", "Entities/Disabled", "Entities/Helpers (editor only)", "Entities/Particles",
        ], static path => path is "world_layer_base" or "Entities" or "Entities/Editor only" or "Entities/Particles", out var shownLayers);

        var visGroups = new CheckItems(
        [
            "Tool Brushes/Block Light", "Tool Brushes/Clip/Clip", "Tool Brushes/Clip/Grenades", "Tool Brushes/Place", "Tool Brushes/Skybox",
        ], static _ => true, out var shownVisGroups);

        var collision = new CheckItems(
        [
            "blocklight", "Default", "Default/not csgo_thrown_grenade", "default/not csgo_thrown_grenade, player", "Default/not player", "solid",
        ], static _ => false, out _);

        var oddPaths = new CheckItems(["/a", "a/", "a//b", "", "back\\slash", "BACK\\slash"], static _ => true, out var shownOddPaths);

        LayerRows = new CheckRows(layers, startsFolded: true, "Entities");
        VisGroupRows = new CheckRows(visGroups, startsFolded: true);
        CollisionRows = new CheckRows(collision, startsFolded: true);
        OddRows = new CheckRows(oddPaths);

        // The group above stays checked
        shownVisGroups = visGroups.Check(shownVisGroups, "Tool Brushes/Place", isChecked: false);

        string[] checkedTexts = [.. shownLayers, .. shownVisGroups, .. shownOddPaths, .. AttachmentNames];
        checkedRows.Set(checkedTexts.ToImmutableHashSet(StringComparer.OrdinalIgnoreCase));
    }

    public void BuildAttachments(Ui ui) => ui.CheckList("Attachments", AttachmentRows, CheckedRows);

    /// <summary>Builds the trees and all other lists.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="hasCollision">Whether the tree with the collision is enabled.</param>
    public void Build(Ui ui, bool hasCollision)
    {
        if (ui.CheckTree("World Layers", LayerRows, CheckedRows.Value) is { } layer)
        {
            Check(LayerRows.Items, layer.Path, layer.IsChecked);
        }

        ui.CheckTree("Auto Vis Groups", VisGroupRows, CheckedRows);

        using (ui.Disable(!hasCollision))
        {
            ui.CheckTree("Collision", CollisionRows, CheckedRows);
        }

        ui.CheckTree("Odd paths", OddRows, CheckedRows);
        ui.CheckTree("Tree without rows", NoRows, CheckedRows);
        ui.CheckList("Texture Conversion", ConversionRows, CheckedRows);
        ui.CheckList("Filter", FilterRows, CheckedRows, largestRowCount: 12);
    }
}
#endif
