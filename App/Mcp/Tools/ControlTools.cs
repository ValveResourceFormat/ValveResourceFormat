#if DEBUG
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ValveResourceFormat.App.Shell;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.Mcp;

/// <summary>Tools that find and operate any control of the window.</summary>
internal sealed class ControlTools(ControlFinder finder)
{
    [Tool("List the controls of the whole window in reading order. 'bounds' is [x, y, width, height] in pixels of the window. 'source' is the line of code that builds the control. 'value' of a slider is from 0 to 1, and of a separator the part that the left side takes. A separator with the name of a column is its right edge, and the 'value' the part of the table that the column takes. 'position' of a tab counts from 1 to 'total' in its bar. 'total' of a tree, table, listbox or grid is the number of rows, without those below a collapsed one, and 'value' the text of the selected row, missing while several are selected. 'value' of a column_header is the direction while the table is sorted by the column. A dropdown has the chosen item as 'value' and all items as rows. A textbox that only shows a text has its lines as rows, folded ones too. 'description' is the message of a dialog, or the tooltip, unless it only repeats the name. 'scroll' of a scroll_area is [position, largest position] in pixels, and missing while everything fits.")]
    private async Task<object> FindControls(
        [Description("Whole name, ignoring case. A control in a named row has the name of the row in front.")] string? name = null,
        [Description("Title of the group around the control, or 'none' for controls outside of all groups.")] string? group = null,
        [Description("Kind of the control.")] Role? kind = null,
        [Description("Seconds to wait until a control fits, for a result that comes later.")][Range(0, 60)] int wait = 0,
        [Description("Index of the first row in 'items', for a tree, table, listbox, dropdown, grid or textbox.")][Range(0, int.MaxValue)] int offset = 0,
        [Description("Number of rows of a tree, table, listbox, dropdown, grid or textbox to list as 'items', also those out of view, which have no 'bounds'. 'cells' are the texts behind the first column of a table.")][Range(0, 1000)] int limit = 0,
        CancellationToken cancellationToken = default)
    {
        var controls = await UiCalls.LimitWait(token => finder.Find(name, group, kind, token), cancellationToken).ConfigureAwait(false);

        if (controls.Count == 0 && wait > 0)
        {
            controls = await WaitForAny(name, group, kind, wait, cancellationToken).ConfigureAwait(false);
        }

        var replies = new List<object>();

        foreach (var control in controls)
        {
            replies.Add(await Describe(control, offset, limit, cancellationToken).ConfigureAwait(false));
        }

        return replies;
    }

    /// <summary>Waits until a control fits.</summary>
    /// <returns>Controls that fit, or an empty list after <paramref name="seconds"/>.</returns>
    private async Task<List<ControlEntry>> WaitForAny(string? name, string? group, Role? kind, int seconds, CancellationToken cancellationToken)
    {
        try
        {
            return await UiCalls.LimitWait(token => finder.WaitForAny(name, group, kind, token), cancellationToken, TimeSpan.FromSeconds(seconds)).ConfigureAwait(false);
        }
        catch (ToolException)
        {
            // No control fits in time
            return [];
        }
    }

    [Tool("Operate one control of the window as a user would, and return its state after the next frame. The reply is empty when the control is gone by then. For a later result, call find_controls with 'wait'.")]
    private async Task<object> UseControl(
        [Description("Name from find_controls, ignoring case.")] string name,
        [Description("'press' a button, an item of a menu or a column_header to sort, 'expand' or 'collapse' a group, 'set' or 'submit' the text of a textbox, 'set' a number, slider, separator, checkbox or dropdown, 'increment' or 'decrement' a number or slider by a step, 'select' or 'close' a tab, open its 'menu', 'focus' a control, 'scroll_into_view' anything in a scroll_area, or 'line_up', 'line_down', 'page_up' or 'page_down' to scroll the area. With 'item', 'select', 'open', 'expand', 'collapse' or 'scroll_into_view' a row of a tree or open its 'menu', 'select', 'open' or 'scroll_into_view' a row of a table, 'select' or 'scroll_into_view' a row of a listbox, 'select' an item of a dropdown, or 'select', 'expand', 'collapse' or 'scroll_into_view' a line of a textbox. 'copy' the selected text of a textbox. 'open' does the same as a double click.")] ControlAction action,
        [Description("Group from find_controls, or 'none'. Only needed when two controls share a name.")] string? group = null,
        [Description("Kind from find_controls. Only needed when two controls share a name and a group.")] Role? kind = null,
        [Description("Index in the reply of find_controls for the same name, group and kind. Only needed when several controls share all three.")][Range(0, int.MaxValue)] int? index = null,
        [Description("Index of the row in a tree, table, listbox or dropdown, as in 'items' of find_controls, or of the line in a textbox. The other indices change when a row expands or collapses, or the table sorts.")][Range(0, int.MaxValue)] int? item = null,
        [Description("New text for 'set', also for a number. From 0 to 1 for a slider or separator, 'true' or 'false' for a checkbox, and the text of an item for a dropdown. A number beyond the range goes to its end.")] string? value = null,
        CancellationToken cancellationToken = default)
    {
        var control = await UiCalls.LimitWait(token => finder.Use(name, action, value, group, kind, index, item, token), cancellationToken).ConfigureAwait(false);

        if (control == null)
        {
            return new { };
        }

        var rowCount = item == null ? 0 : 1;
        return await Describe(control, item ?? 0, rowCount, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Describes a control, with some of the rows of a list.</summary>
    private async Task<object> Describe(ControlEntry control, int offset, int limit, CancellationToken cancellationToken)
    {
        List<RowEntry> rows = [];

        if (control.HasRows && limit > 0)
        {
            rows = await UiCalls.LimitWait(token => finder.GetRows(control, offset, limit, token), cancellationToken).ConfigureAwait(false);
        }

        return Describe(control, rows);
    }

    /// <summary>Describes a boolean, a number with limits, or a text. The place of a slider without a text, or of a separator, is from 0 to 1.</summary>
    private static object? DescribeValue(ControlEntry control)
    {
        if (control.Role == Role.Checkbox)
        {
            return bool.Parse(control.Value!);
        }

        if (control.Number is not { } number)
        {
            return control.Value;
        }

        if (control.Role is Role.Slider or Role.Separator)
        {
            if (control.Value != null)
            {
                return control.Value;
            }

            return (float)Math.Clamp((number.Value - number.Smallest) / (number.Largest - number.Smallest), 0, 1);
        }

        if (number.IsWhole)
        {
            return new { Value = (int)number.Value, Min = (int)number.Smallest, Max = (int)number.Largest };
        }

        return new { Value = (float)number.Value, Min = (float)number.Smallest, Max = (float)number.Largest };
    }

    private static object Describe(ControlEntry control, List<RowEntry> rows) => new
    {
        Kind = control.Role,
        control.Name,
        control.Group,

        // Replies leave out an empty string, but the empty text of a field is a value
        Value = DescribeValue(control),

        control.Shortcut,
        control.Description,

        Disabled = McpJson.Flag(!control.IsEnabled),
        Hidden = McpJson.Flag(control.IsHidden),
        Focused = McpJson.Flag(control.IsFocused),
        Expanded = control.IsExpanded,
        Selected = McpJson.Flag(control.IsSelected),
        Position = McpJson.Positive(control.Position),
        Total = McpJson.Positive(control.Total),
        Bounds = control.IsHidden ? null : ToArray(control.Bounds),
        Scroll = control.ScrollRange > 0 ? new[] { control.ScrollPosition, control.ScrollRange } : null,
        Items = rows.Select(Describe).ToList(),
        Source = control.Source.ToString(),
    };

    private static object Describe(RowEntry row) => new
    {
        row.Index,
        row.Text,
        row.Cells,
        row.Depth,
        Selected = McpJson.Flag(row.IsSelected),
        Focused = McpJson.Flag(row.IsFocused),
        Expanded = row.IsExpanded,
        Bounds = row.Bounds is { } bounds ? ToArray(bounds) : null,
    };

    private static int[] ToArray(Rectangle place) => [place.X, place.Y, place.Width, place.Height];
}
#endif
