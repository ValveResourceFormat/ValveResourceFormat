#if DEBUG
using System.Collections.Immutable;
using System.Linq;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.Shell;

/// <summary>Lists of paths, and lists and trees with check boxes.</summary>
internal sealed class GalleryLists : GalleryPage
{
    /// <summary>Rows that are checked in the lists and trees.</summary>
    private sealed class CheckedRows : IValue<ImmutableHashSet<string>>
    {
        public ImmutableHashSet<string> Value { get; private set; } = [];

        public void Set(ImmutableHashSet<string> value) => Value = value;

        /// <summary>Checks or unchecks an item of a tree with everything below.</summary>
        public void Check(CheckItems tree, string path, bool isChecked) => Value = tree.Check(Value, path, isChecked);
    }

    private static readonly string[] Paths = [.. Enumerable.Range(1, 9).Select(static number => $@"D:\Steam\steamapps\common\Game with a long name {number}\game\csgo\pak01_dir.vpk")];

    private const int LineCount = 4;

    /// <summary>Lines that are cut at the end or in the middle, and some without the second text.</summary>
    private static readonly ListLine[] Lines =
    [
        new("Weapon.Clipout", "Sound"),
        new("Footstep & a name that is too long for the narrow list", "TaggedSound", IsSoft: true),
        new("particles/weapons/cs_weapon_fx/weapon_muzzle_flash_assaultrifle.vpcf", "Particle"),
        new("", "Foot"),
    ];

    private static readonly ListLine[] NoLines = [new("No events", IsSoft: true)];

    private readonly TextRows SelectedPaths = new(Paths) { SelectedText = Paths[1] };
    private readonly TextRows FocusedPaths = new(Paths[..3], getIcon: static _ => AppIcons.ForExtension("vpk"));
    private readonly TextRows DisabledPaths = new(Paths) { SelectedText = Paths[1] };
    private readonly TextRows NoPaths = new([], "No paths");
    private readonly GalleryChecks Checks;

    public GalleryLists(Tab tab) : base(tab, "Lists and check lists")
    {
        var checkedRows = new CheckedRows();
        Checks = new GalleryChecks(checkedRows, checkedRows.Check);
    }

    protected override void Build(Ui ui)
    {
        using (ui.Group("Lists of paths"))
        using (ui.Row(wraps: true, hasSpacing: true))
        {
            BuildPathLists(ui);
        }

        using (ui.Group("Lines that only show"))
        using (ui.Row(wraps: true, hasSpacing: true))
        {
            BuildLines(ui);
        }

        Checks.BuildAttachments(ui);
        Checks.Build(ui, hasCollision: false);
    }

    private static void BuildLines(Ui ui)
    {
        using (OpenNamed(ui, "Wide", FormWidth))
        {
            ui.LineList("Wide", Lines);
        }

        using (OpenNamed(ui, "Narrow"))
        {
            ui.LineList("Narrow", Lines);
        }

        using (OpenNamed(ui, "Fixed height"))
        {
            ui.LineList("Fixed height", NoLines, LineCount);
        }

        using (OpenNamed(ui, "Disabled"))
        using (ui.Disable(true))
        {
            ui.LineList("Disabled", Lines);
        }
    }

    private void BuildPathLists(Ui ui)
    {
        using (OpenNamed(ui, "Selected", FormWidth))
        {
            ui.PathList("", SelectedPaths);
        }

        using (OpenNamed(ui, "Focused, nothing selected", FormWidth))
        {
            ui.NextLooks(new ControlLook(ControlState.Normal, HasFocusRing: true));
            ui.PathList("", FocusedPaths);
        }

        using (OpenNamed(ui, "Disabled", FormWidth))
        using (ui.Disable(true))
        {
            ui.PathList("", DisabledPaths);
        }

        using (OpenNamed(ui, "Without paths", FormWidth))
        {
            ui.PathList("", NoPaths);
        }
    }
}
#endif
