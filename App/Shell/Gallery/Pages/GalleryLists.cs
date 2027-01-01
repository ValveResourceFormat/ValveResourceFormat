#if DEBUG
using System.Collections.Immutable;
using System.Linq;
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

    private readonly TextRows SelectedPaths = new(Paths) { SelectedText = Paths[1] };
    private readonly TextRows FocusedPaths = new(Paths);
    private readonly TextRows DisabledPaths = new(Paths) { SelectedText = Paths[1] };
    private readonly TextRows NoPaths = new([]);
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

        Checks.BuildAttachments(ui);
        Checks.Build(ui, hasCollision: false);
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
