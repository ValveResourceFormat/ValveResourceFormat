#if DEBUG
using ValveResourceFormat.App.Main;
using ValveResourceFormat.App.Viewers;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.Mcp;

/// <summary>
/// Sidebar and buttons of a view in a window that nobody sees, with all groups open.
/// Create one for each call. UI thread only.
/// </summary>
internal sealed class SidebarWindow
{
    private readonly Application App;

    private readonly UiWindow Window;

    /// <summary>Page of the view in the window of the app, which gets the focus.</summary>
    private readonly Page ShownPage;

    /// <summary>View with the controls.</summary>
    public ViewerView View { get; }

    /// <param name="tab">Tab with the view.</param>
    /// <param name="view">View with the first viewer of the tab.</param>
    public SidebarWindow(Tab tab, ViewerView view)
    {
        var page = new Page(view.BuildControls, jobs: tab.Jobs);

        View = view;
        App = tab.App;
        Window = new UiWindow(App.Fonts, ui => ui.BuildPage(page));
        tab = TabFinder.GetShown(tab);
        ShownPage = (tab.View as InnerTabsView)?.ViewerTab?.Page ?? tab.Page;
    }

    /// <summary>Builds the controls again, and lists the sidebar from top to bottom and the buttons from left to right. The buttons come first when the sidebar is at the right.</summary>
    public List<ControlEntry> List()
    {
        var entries = Window.DescribeUnpainted(App.Windows[0].Content.Scale);
        var controls = new List<ControlEntry>();

        for (var i = 0; i < entries.Count; i++)
        {
            var entry = entries[i];
            var next = i + 1 < entries.Count ? entries[i + 1] : null;

            // The field beside a slider has the same value, with more decimal places
            var hasField = entry.Role == Role.Slider && next is { Role: Role.NumberField } && next.Name == entry.Name;

            if (IsListed(entry) && !hasField)
            {
                controls.Add(entry);
            }
        }

        return controls;
    }

    /// <summary>Whether the tools list a control. <c>find_controls</c> lists all others too.</summary>
    private static bool IsListed(ControlEntry entry)
    {
        if (entry.IsVectorComponent || entry is { Group: "Camera", Name: "Saved Camera" })
        {
            return false;
        }

        // Playback of an animation graph
        if (entry is { Group: "SYSTEM", Name: "Speed" or "Pause" or "Play" or "Step" })
        {
            return false;
        }

        return entry.Role switch
        {
            Role.Checkbox or Role.Toggle or Role.Dropdown or Role.RadioGroup or Role.Slider or Role.NumberField or Role.Vector => true,

            // The title of a section is the group of its rows already
            Role.Label => entry.Name != entry.Group,
            Role.ListBox or Role.Tree => entry.GetRows(0, 1) is [{ IsChecked: not null }],

            // A button with a value is a color
            Role.Button => entry.Value == null,
            _ => false,
        };
    }

    /// <summary>Gets the title of the group around a control, or null. A group that repeats the name of a list or tree does not count.</summary>
    public static string? GetGroup(ControlEntry control)
    {
        var isList = control.Role is Role.ListBox or Role.Tree;
        return isList && control.Group == control.Name ? null : control.Group;
    }

    /// <summary>Changes a control from the last <see cref="List"/>, as a click of the user does.</summary>
    /// <returns>False when the control or item can't have the value.</returns>
    /// <inheritdoc cref="UiWindow.Act"/>
    public bool Act(ControlEntry entry, ControlAction action, string? value = null, int? row = null, string? path = null)
    {
        var isDone = Window.Act(entry, action, value, row, path);

        if (isDone && entry.FocusesMain)
        {
            ShownPage.FocusMain();
        }

        return isDone;
    }
}
#endif
