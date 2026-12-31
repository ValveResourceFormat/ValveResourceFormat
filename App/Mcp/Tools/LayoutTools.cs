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

/// <summary>Tools that describe the layout of the window.</summary>
internal sealed class LayoutTools(ControlFinder finder)
{
    [Tool("Describe the innermost box of the layout at a point of the window, or the box of a control, with the boxes 'around' it up to the window, and its 'children'. Rows and columns are boxes too. At the icon or text of a button, tab or menu item, the box is that control. All sizes are in pixels, except that 'unscaled_bounds' is at 100% scale. 'bounds' is [x, y, width, height], 'smallest_size' and 'largest_size' are [width, height] with null for no limit, and 'padding' is [left, top, right, bottom]. 'reaches_out_of_parent' marks a box that reaches out of the one around it, or over its padding, and 'clipped' a box that another one around cuts off inside of the window. 'source' is the line of code that builds the box.")]
    private async Task<object> InspectLayout(
        [Description("Point in pixels of the window, as in 'bounds'. Pass 'x' and 'y', or 'name'.")] int? x = null,
        [Description("Point in pixels of the window, as in 'bounds'.")] int? y = null,
        [Description("Name from find_controls, ignoring case.")] string? name = null,
        [Description("Group from find_controls, or 'none'. Only needed when two controls share a name.")] string? group = null,
        [Description("Kind from find_controls. Only needed when two controls share a name and a group.")] Role? kind = null,
        [Description("Index in the reply of find_controls for the same name, group and kind. Only needed when several controls share all three.")][Range(0, int.MaxValue)] int? index = null,
        CancellationToken cancellationToken = default)
    {
        var layout = await UiCalls.LimitWait(token => Inspect(x, y, name, group, kind, index, token), cancellationToken).ConfigureAwait(false);

        return new
        {
            layout.Box.Scale,
            Box = Describe(layout.Box),
            Around = layout.Around.Select(Describe).ToList(),
            Children = layout.Children.Select(Describe).ToList(),
        };
    }

    [Tool("List what looks like a mistake in the layout of the window, with its dialogs and the open menu. 'unnamed' has the controls that take input and have no name. 'reaching_out' has the content that reaches out of the box around it, or over its padding, and only the furthest of several that push each other out of a row or column. 'unreadable' has the texts that are too high for their place or have no width left, and once the box around several texts that has no width. 'shortened' has the texts that are cut with '...', on purpose or not. A list without an entry is left out, so {} means that nothing was found. Content that is scrolled out of view is checked too, except for the placeholder of a field. 'bounds' is [x, y, width, height] and 'missing_size' the [width, height] that is lacking, in pixels, which a placeholder doesn't have. 'source' is the line of code that builds the box.")]
    private async Task<object> CheckLayout(CancellationToken cancellationToken = default)
    {
        var findings = await UiCalls.LimitWait(finder.CheckLayout, cancellationToken).ConfigureAwait(false);

        return new
        {
            Unnamed = findings.Unnamed.Select(Describe).ToList(),
            ReachingOut = findings.ReachingOut.Select(Describe).ToList(),
            Unreadable = findings.Unreadable.Select(Describe).ToList(),
            Shortened = findings.Shortened.Select(Describe).ToList(),
        };
    }

    private static object Describe(LayoutFinding finding) => new
    {
        finding.Box.Kind,
        finding.Box.Name,
        Bounds = GetBounds(finding.Box),
        MissingSize = finding.MissingSize.IsEmpty ? null : new[] { finding.MissingSize.Width, finding.MissingSize.Height },
        Source = finding.Box.Source?.ToString(),
    };

    private static int[] GetBounds(LayoutBox box) => [box.Place.X, box.Place.Y, box.Place.Width, box.Place.Height];

    private Task<LayoutInspection> Inspect(int? x, int? y, string? name, string? group, Role? kind, int? index, CancellationToken cancellationToken)
    {
        if (name != null && x == null && y == null)
        {
            return finder.InspectLayout(name, group, kind, index, cancellationToken);
        }

        if (name == null && x is { } left && y is { } top)
        {
            return finder.InspectLayout(new Point(left, top), cancellationToken);
        }

        throw new ArgumentException("Pass 'x' and 'y' for a point, or 'name' for a control.");
    }

    private static object Describe(LayoutBox box) => new
    {
        box.Kind,
        box.Name,
        Bounds = GetBounds(box),
        UnscaledBounds = new[] { box.ToUnscaled(box.Place.X), box.ToUnscaled(box.Place.Y), box.ToUnscaled(box.Place.Width), box.ToUnscaled(box.Place.Height) },
        SmallestSize = new[] { box.SmallestSize.Width, box.SmallestSize.Height },
        LargestSize = new[] { GetLimit(box.LargestSize.Width), GetLimit(box.LargestSize.Height) },
        Padding = new[] { box.PaddingLeft, box.PaddingTop, box.PaddingRight, box.PaddingBottom },
        box.Gap,
        ReachesOutOfWindow = McpJson.Flag(box.ReachesOutOfWindow),
        ReachesOutOfParent = McpJson.Flag(box.ReachesOutOfParent),
        Clipped = McpJson.Flag(box.IsClipped),
        Source = box.Source?.ToString(),
    };

    private static int? GetLimit(int size) => size == int.MaxValue ? null : size;
}
#endif
