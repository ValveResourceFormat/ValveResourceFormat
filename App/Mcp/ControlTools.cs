#if DEBUG
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ValveResourceFormat.App.Shell;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.Mcp;

/// <summary>Tools that find and operate any control of the window.</summary>
internal sealed class ControlTools(ControlFinder finder)
{
    [Tool("List the controls of the whole window in reading order. 'bounds' is [x, y, width, height] in pixels of the window. 'source' is the line of code that builds the control. 'position' of a tab counts from 1 to 'total' in its bar. 'description' is the tooltip, unless it only repeats the name. 'scroll' of a scroll_area is [position, largest position] in pixels, and missing while everything fits.")]
    private async Task<object> FindControls(
        [Description("Whole name, ignoring case. A control in a named row has the name of the row in front.")] string? name = null,
        [Description("Title of the group around the control, or 'none' for controls outside of all groups.")] string? group = null,
        [Description("Kind of the control.")] Role? kind = null,
        [Description("Seconds to wait until a control fits, for a result that comes later.")][Range(0, 60)] int wait = 0,
        CancellationToken cancellationToken = default)
    {
        var controls = await UiCalls.LimitWait(token => finder.Find(name, group, kind, token), cancellationToken).ConfigureAwait(false);

        if (controls.Count == 0 && wait > 0)
        {
            controls = await WaitForAny(name, group, kind, wait, cancellationToken).ConfigureAwait(false);
        }

        return controls.Select(Describe).ToList();
    }

    /// <summary>Waits until a control fits.</summary>
    /// <returns>Controls that fit, or an empty list after <paramref name="seconds"/>.</returns>
    private async Task<List<ControlEntry>> WaitForAny(string? name, string? group, Role? kind, int seconds, CancellationToken cancellationToken)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(TimeSpan.FromSeconds(seconds));

        try
        {
            return await finder.WaitForAny(name, group, kind, limit.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (limit.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            return [];
        }
    }

    [Tool("Operate one control of the window as a user would, and return its state after the next frame. The reply is empty when the control is gone by then. For a later result, call find_controls with 'wait'.")]
    private async Task<object> UseControl(
        [Description("Name from find_controls, ignoring case.")] string name,
        [Description("'press' a button or an item of a menu, 'set' or 'submit' the text of a textbox, 'select' or 'close' a tab, open its 'menu', 'focus' a control, 'scroll_into_view' anything in a scroll_area, or 'line_up', 'line_down', 'page_up' or 'page_down' to scroll the area.")] ControlAction action,
        [Description("Group from find_controls, or 'none'. Only needed when two controls share a name.")] string? group = null,
        [Description("Kind from find_controls. Only needed when two controls share a name and a group.")] Role? kind = null,
        [Description("Index in the reply of find_controls for the same name, group and kind. Only needed when several controls share all three.")][Range(0, int.MaxValue)] int? index = null,
        [Description("New text for 'set'.")] string? value = null,
        CancellationToken cancellationToken = default)
    {
        var control = await UiCalls.LimitWait(token => finder.Use(name, action, value, group, kind, index, token), cancellationToken).ConfigureAwait(false);
        return control == null ? new { } : Describe(control);
    }

    private static object Describe(ControlEntry control) => new
    {
        Kind = control.Role,
        control.Name,
        control.Group,

        // Replies leave out an empty string, but the empty text of a field is a value
        Value = (object?)control.Value,

        control.Shortcut,
        control.Description,

        Disabled = McpJson.Flag(!control.IsEnabled),
        Hidden = McpJson.Flag(control.IsHidden),
        Focused = McpJson.Flag(control.IsFocused),
        Selected = McpJson.Flag(control.IsSelected),
        Position = control.Total > 0 ? control.Position : (int?)null,
        Total = control.Total > 0 ? control.Total : (int?)null,
        Bounds = control.IsHidden ? null : new[] { control.Bounds.X, control.Bounds.Y, control.Bounds.Width, control.Bounds.Height },
        Scroll = control.ScrollRange > 0 ? new[] { control.ScrollPosition, control.ScrollRange } : null,
        Source = control.Source.ToString(),
    };
}
#endif
