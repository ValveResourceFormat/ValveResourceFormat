#if DEBUG
using System.ComponentModel;
using System.Globalization;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Threading.Tasks;
using ValveResourceFormat.App.Drawing;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.App.Shell;
using ValveResourceFormat.App.Viewers;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.Mcp;

/// <summary>Tools that read and change the controls of a view, in the sidebar and over the picture.</summary>
internal sealed class SidebarTools(Application app, TabFinder tabFinder, ViewerFinder viewerFinder, ControlFinder controlFinder)
{
    [Tool("List the sidebar and toolbar controls of a tab, top to bottom, in runs that share a 'group'. Kinds: checkbox, toggle, dropdown, radiogroup, list (checked items), tree (checked items by path, where an item checks the items below it), slider (0 to 1), number (with its range), vector, button and text. The render mode dropdown is in the Toolbar group.", Viewer = typeof(GLBaseControl))]
    private async Task<object> ListControls(
        [Description("Tab id. Defaults to the active tab.")] int? tab = null,
        [Description("Include the items of dropdowns, radiogroups, lists and trees. An animation list can have hundreds.")] bool items = false,
        CancellationToken cancellationToken = default)
    {
        var (found, _) = await viewerFinder.Find<GLBaseControl>(tab, cancellationToken).ConfigureAwait(false);
        return await app.OnUi(() => DescribeRuns(OpenSidebar(found).List(), items), cancellationToken).ConfigureAwait(false);
    }

    private SidebarWindow OpenSidebar(Tab tab)
    {
        tabFinder.RequireOpen(tab);
        return new SidebarWindow(tab, TabFinder.GetView(tab)!);
    }

    /// <summary>Describes the controls in runs of the same group.</summary>
    private static List<object> DescribeRuns(List<ControlEntry> controls, bool items)
    {
        var runs = new List<object>();
        var start = 0;

        while (start < controls.Count)
        {
            var group = SidebarWindow.GetGroup(controls[start]);
            var end = start + 1;

            while (end < controls.Count && SidebarWindow.GetGroup(controls[end]) == group)
            {
                end++;
            }

            runs.Add(new
            {
                Group = group,
                Controls = controls.GetRange(start, end - start).ConvertAll(control => Describe(control, items, group: null)),
            });

            start = end;
        }

        return runs;
    }

    /// <summary>Describes a control for a reply. UI thread only.</summary>
    /// <param name="control">Control to describe.</param>
    /// <param name="withItems">Whether to list the items of a dropdown, radio group, list or tree.</param>
    /// <param name="group">Title of the group to add, or null for none.</param>
    private static object Describe(ControlEntry control, bool withItems, string? group) => new
    {
        Kind = DescribeKind(control.Role),
        control.Name,
        Group = group,
        Value = DescribeValue(control),
        Items = withItems ? DescribeItems(control) : null,
        Disabled = McpJson.Flag(!control.IsEnabled),
        Hidden = McpJson.Flag(control.IsHidden),
    };

    private static object DescribeKind(Role role) => role == Role.ListBox ? "list" : role;

    private static object? DescribeValue(ControlEntry control) => control.Role switch
    {
        Role.Toggle => control.IsSelected,
        Role.Vector => Array.ConvertAll(control.Value!.Split(' '), static number => float.Parse(number, CultureInfo.InvariantCulture)),
        Role.ListBox or Role.Tree or Role.Label => null,
        _ => ControlTools.DescribeValue(control),
    };

    /// <summary>Describes the texts of a dropdown or of radio buttons, or the states of a list or tree by path. Null for any other control.</summary>
    private static object? DescribeItems(ControlEntry control) => control.Role switch
    {
        Role.Dropdown or Role.RadioGroup => control.GetRows(0, control.Total).ConvertAll(static row => row.IsHeader ? $"-- {row.Text} --" : row.Text),
        Role.ListBox or Role.Tree => DescribeStates(control.ItemStates!),
        _ => null,
    };

    private static Dictionary<string, bool> DescribeStates(List<(string Path, bool IsChecked)> items)
    {
        var states = new Dictionary<string, bool>();

        foreach (var (path, isChecked) in items)
        {
            states[path] = isChecked;
        }

        return states;
    }

    [Tool("Change sidebar or toolbar controls in order, as a user would. Stops at the first change that fails and keeps the changes before it. Returns each changed control. On a map, the Exposure slider sets a manual exposure of 10 times its value, even when the value does not change, until the tab is reloaded. 'exposure' then gives the mode and value.", Viewer = typeof(GLBaseControl))]
    private async Task<object> SetControls(
        [Description("Tab id. Defaults to the active tab.")] int? tab,
        [Description("'name' is the name from list_controls. Give 'group' only when two controls share a name. 'item' is the list item or the tree path, such as 'Clip/Player Clip'. 'value' is true or false for a checkbox, toggle or item, the item text or index for a dropdown or radiogroup, a number for a slider or number, and a number array for a vector. Omit it to press a button.")] List<ControlChange> changes,
        CancellationToken cancellationToken = default)
    {
        var (found, viewer) = await viewerFinder.Find<GLBaseControl>(tab, cancellationToken).ConfigureAwait(false);
        var size = await viewerFinder.Show(found, viewer, cancellationToken).ConfigureAwait(false);
        var sidebar = await app.OnUi(() => OpenSidebar(found), cancellationToken).ConfigureAwait(false);

        var changed = await UiCalls.LimitWait(token => ApplyAll(found, sidebar, changes, token), cancellationToken, error: UiCalls.UnendedWorkError).ConfigureAwait(false);
        await viewerFinder.Redraw(found, viewer, size, cancellationToken).ConfigureAwait(false);

        object? exposure = null;

        if (viewer is GLSceneViewer sceneViewer && changed.Exists(static control => control.Name == "Exposure"))
        {
            exposure = await viewerFinder.Run(found, sceneViewer, () => StatsTools.DescribeExposure(sceneViewer), cancellationToken).ConfigureAwait(false);
        }

        // After the last change, because a change can also affect the controls of the ones before
        return await app.OnUi(() => new { Controls = DescribeChanged(sidebar, changed), Exposure = exposure }, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Describes the current state of controls. A list or tree comes with the items, because only they have the state.</summary>
    private static List<object> DescribeChanged(SidebarWindow sidebar, List<ControlEntry> changed)
    {
        var controls = sidebar.List();
        var replies = new List<object>();

        foreach (var control in changed)
        {
            // A later change can have removed the control
            if (controls.Find(control.IsSameControl) is { } current)
            {
                replies.Add(Describe(current, withItems: current.Role is Role.ListBox or Role.Tree, SidebarWindow.GetGroup(current)));
            }
        }

        return replies;
    }

    /// <summary>Makes one change after the other, until one fails.</summary>
    /// <returns>Each changed control once, in the order of its first change.</returns>
    private async Task<List<ControlEntry>> ApplyAll(Tab tab, SidebarWindow sidebar, List<ControlChange> changes, CancellationToken cancellationToken)
    {
        var changed = new List<ControlEntry>();

        for (var i = 0; i < changes.Count; i++)
        {
            ControlEntry control;

            try
            {
                control = await Apply(tab, sidebar, changes[i], cancellationToken).ConfigureAwait(false);
            }
            catch (Exception e) when (i > 0 && e is ToolException or ArgumentException)
            {
                throw new ToolException(string.Create(CultureInfo.InvariantCulture, $"Change {i + 1} of {changes.Count} failed. The changes before it stay applied. {e.Message}"));
            }

            if (!changed.Exists(control.IsSameControl))
            {
                changed.Add(control);
            }
        }

        return changed;
    }

    /// <summary>Makes a change as a user does, but moves the camera without a glide.</summary>
    /// <returns>Changed control.</returns>
    private async Task<ControlEntry> Apply(Tab tab, SidebarWindow sidebar, ControlChange change, CancellationToken cancellationToken)
    {
        if (sidebar.View.GLViewer is not GLSceneViewer viewer)
        {
            return await ApplyAndWait(tab, sidebar, change, cancellationToken).ConfigureAwait(false);
        }

        var earlier = await viewerFinder.Run(tab, viewer, () => GetPlace(viewer), cancellationToken).ConfigureAwait(false);
        var control = await ApplyAndWait(tab, sidebar, change, cancellationToken).ConfigureAwait(false);

        await viewerFinder.Run(tab, viewer, () =>
        {
            // Walking never glides, and SaveCameraForTransition would end it
            if (!viewer.Input.WalkMode && GetPlace(viewer) != earlier)
            {
                viewer.Input.SaveCameraForTransition(transitionDuration: 0f);
            }

            return true;
        }, cancellationToken).ConfigureAwait(false);

        return control;
    }

    /// <summary>Gets the place of the camera, which is the end of the glide during one. Viewer thread only.</summary>
    private static (Vector3 Location, Vector3 Angles) GetPlace(GLSceneViewer viewer)
    {
        var camera = viewer.Input.Camera;
        return (camera.Location, camera.GetQAngle());
    }

    /// <summary>Makes a change. Waits until the viewer has applied it and the started jobs have ended or ask the user.</summary>
    /// <returns>Changed control.</returns>
    private async Task<ControlEntry> ApplyAndWait(Tab tab, SidebarWindow sidebar, ControlChange change, CancellationToken cancellationToken)
    {
        var view = sidebar.View;
        var viewer = view.GLViewer;

        var (control, work, earlierFailure) = await app.OnUi(() =>
        {
            tabFinder.RequireOpen(tab);

            var failure = view.LastFailure;
            var started = new StartedWork(app, tab);
            var found = change.FindIn(sidebar.List());
            change.Apply(sidebar, found);
            started.Collect();

            return (found, started, failure);
        }, cancellationToken).ConfigureAwait(false);

        // Number of the last change to wait for, or null until the jobs have ended, which can send changes too
        long? lastChange = null;

        await controlFinder.WaitFor(() =>
        {
            tabFinder.RequireOpen(tab);
            ViewerFinder.ThrowIfFailed(viewer);

            if (lastChange == null && work.HasEnded)
            {
                lastChange = viewer.LastChange;
            }

            if (lastChange is not { } number || !viewer.HasApplied(number))
            {
                return null;
            }

            var failure = view.LastFailure == earlierFailure ? null : view.LastFailure;

            if ((work.Error ?? failure) is { } error)
            {
                ExceptionDispatchInfo.Throw(error);
            }

            return work;
        }, cancellationToken).ConfigureAwait(false);

        return control;
    }
}
#endif
