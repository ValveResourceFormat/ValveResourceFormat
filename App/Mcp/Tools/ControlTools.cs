#if DEBUG
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using ValveResourceFormat.App.Shell;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.Mcp;

/// <summary>Tools that find and operate any control of the window.</summary>
internal sealed class ControlTools(ControlFinder finder)
{
    [Tool("List the controls of the whole window in reading order. 'bounds' is [x, y, width, height] in pixels of the window. 'source' is the line of code that builds the control. 'value' of a slider is from 0 to 1, and of a separator the part that the left side takes. A separator with the name of a column is its right edge, and the 'value' the part of the table that the column takes. 'position' of a tab counts from 1 to 'total' in its bar. 'total' of a tree, table, listbox or grid is the number of rows, without those below a collapsed one, and 'value' the text of the selected row, missing while several are selected. 'value' of a column_header is the direction while the table is sorted by the column. A dropdown has the chosen item as 'value' and all items as rows. A textbox that only shows a text has its lines as rows, folded ones too. The viewport of a graph has its nodes as rows, with type, rows and connections as 'cells'. 'description' is the message of a dialog, or the tooltip, unless it only repeats the name. A row has one only when its tooltip isn't just its text. 'scroll' of a scroll_area is [position, largest position] in pixels, and missing while everything fits.")]
    private async Task<object> FindControls(
        [Description("Whole name, ignoring case. A control in a named row has the name of the row in front.")] string? name = null,
        [Description("Title of the group around the control, or 'none' for controls outside of all groups.")] string? group = null,
        [Description("Kind of the control.")] Role? kind = null,
        [Description("Seconds to wait until a control fits, for a result that comes later.")][Range(0, 60)] int wait = 0,
        [Description("Index of the first row in 'items', for a tree, table, listbox, dropdown, radiogroup, grid, textbox or the viewport of a graph.")][Range(0, int.MaxValue)] int offset = 0,
        [Description("Number of rows of a tree, table, listbox, dropdown, radiogroup, grid, textbox or the viewport of a graph to list as 'items', also those out of view, which have no 'bounds'. 'cells' are the texts behind the first column of a table.")][Range(0, 1000)] int limit = 0,
        CancellationToken cancellationToken = default)
    {
        var controls = await UiCalls.LimitWait(token => finder.Find(Describe, name, group, kind, token), cancellationToken).ConfigureAwait(false);

        if (controls.Count > 0 || wait == 0)
        {
            return controls;
        }

        try
        {
            return await UiCalls.LimitWait(token => finder.WaitForAny(Describe, name, group, kind, token), cancellationToken, TimeSpan.FromSeconds(wait)).ConfigureAwait(false);
        }
        catch (ToolException)
        {
            // No control fits in time
            return controls;
        }

        object Describe(ControlEntry control) => ControlTools.Describe(control, offset, limit);
    }

    [Tool("Operate one control of the window as a user would, and return its state after the next frame. The reply is empty when the control is gone by then. For a later result, call find_controls with 'wait'.")]
    private async Task<object> UseControl(
        [Description("Name from find_controls, ignoring case.")] string name,
        [Description("'press' a button, a toggle, an item of a menu or a column_header to sort, 'expand' or 'collapse' a group, 'set' or 'submit' the text of a textbox, 'set' a number, vector, slider, separator, checkbox, dropdown or radiogroup, 'increment' or 'decrement' a number or slider by a step, 'select' or 'close' a tab, open its 'menu', 'focus' a control, 'scroll_into_view' anything in a scroll_area, or 'line_up', 'line_down', 'page_up' or 'page_down' to scroll the area. With 'item', 'select', 'open', 'expand', 'collapse' or 'scroll_into_view' a row of a tree or open its 'menu', 'select', 'open' or 'scroll_into_view' a row of a table, open its 'menu', 'press' its button or 'toggle' whether it is one of several selected rows, 'select' or 'scroll_into_view' a row of a listbox, in one with 'items_per_line' also 'open' or 'toggle' a row or open its 'menu', 'select' an item of a dropdown or radiogroup, 'select', 'expand', 'collapse' or 'scroll_into_view' a line of a textbox, or 'select', 'open' or 'scroll_into_view' a node of a graph. 'set' an item that has 'checked' to true or false, with everything below it in a tree. 'copy' the selected text of a textbox. 'open' does the same as a double click, and in a table with values to read follows the link of the row.")] ControlAction action,
        [Description("Group from find_controls, or 'none'. Only needed when two controls share a name.")] string? group = null,
        [Description("Kind from find_controls. Only needed when two controls share a name and a group.")] Role? kind = null,
        [Description("Index in the reply of find_controls for the same name, group and kind. Only needed when several controls share all three.")][Range(0, int.MaxValue)] int? index = null,
        [Description("Index of the row in a tree, table, listbox, dropdown, radiogroup or the viewport of a graph, as in 'items' of find_controls, or of the line in a textbox. The other indices change when a row expands or collapses, or the table sorts.")][Range(0, int.MaxValue)] int? item = null,
        [Description("New text for 'set', also for a number. From 0 to 1 for a slider or separator, 'true' or 'false' for a checkbox, also for an item with 'checked', the text of an item for a dropdown or radiogroup, and numbers with spaces between them for a vector. A number beyond the range goes to its end.")] string? value = null,
        CancellationToken cancellationToken = default)
    {
        var rowCount = item == null ? 0 : 1;
        var control = await UiCalls.LimitWait(token => finder.Use(
            control => Describe(control, item ?? 0, rowCount),
            name, action, value, group, kind, index, item, token), cancellationToken, error: UiCalls.UnendedWorkError).ConfigureAwait(false);

        return control ?? new { };
    }

    /// <summary>Describes a boolean, a number with limits, or a text. The place of a slider without a text, or of a separator, is from 0 to 1.</summary>
    public static object? DescribeValue(ControlEntry control)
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

            var range = number.Largest - number.Smallest;
            return range > 0 ? (float)Math.Clamp((number.Value - number.Smallest) / range, 0, 1) : 0f;
        }

        double? min = number.HasLimits ? number.Smallest : null;
        double? max = number.HasLimits ? number.Largest : null;

        if (number.IsWhole)
        {
            return new { Value = (int)number.Value, Min = (int?)min, Max = (int?)max };
        }

        return new { Value = (float)number.Value, Min = (float?)min, Max = (float?)max };
    }

    /// <summary>Describes a control with some of the rows of a list. UI thread only.</summary>
    private static object Describe(ControlEntry control, int offset, int limit) => new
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
        ItemsPerLine = McpJson.Positive(control.ItemsPerLine),
        Bounds = control.IsHidden ? null : ToArray(control.Bounds),
        Scroll = control.ScrollRange > 0 ? new[] { control.ScrollPosition, control.ScrollRange } : null,
        Items = control.GetRows(offset, limit).ConvertAll(Describe),
        Source = control.Source.ToString(),
    };

    private static object Describe(RowEntry row) => new
    {
        row.Index,
        row.Text,
        row.Cells,
        row.Description,
        row.Depth,
        Selected = McpJson.Flag(row.IsSelected),
        Focused = McpJson.Flag(row.IsFocused),
        Expanded = row.IsExpanded,
        Checked = row.IsChecked,
        Bounds = row.Bounds is { } bounds ? ToArray(bounds) : null,
    };

    private static int[] ToArray(Rectangle place) => [place.X, place.Y, place.Width, place.Height];
}
#endif
