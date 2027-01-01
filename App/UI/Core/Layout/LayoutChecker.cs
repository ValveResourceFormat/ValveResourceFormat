#if DEBUG
using System.Drawing;

namespace ValveResourceFormat.UI.Core;

/// <summary>Searches the last painted layouts for missing names, and for content and texts that don't fit.</summary>
/// <param name="inspector">Inspector that describes the boxes.</param>
internal sealed class LayoutChecker(LayoutInspector inspector)
{
    public LayoutFindings Findings { get; } = new([], [], [], []);

    /// <summary>
    /// Index of the last box without a width that was added to <see cref="LayoutFindings.Unreadable"/>, or 0 for none.
    /// The other texts inside follow directly, and are skipped.
    /// </summary>
    private int SqueezedBox;

    /// <summary>Adds the findings of all boxes in a layout, except for the root.</summary>
    public void Check(Layout layout)
    {
        var elements = layout.AllElements;
        SqueezedBox = 0;

        for (var i = 0; i < elements.Length; i++)
        {
            ref readonly var element = ref elements[i];

            if (!element.IsShown)
            {
                continue;
            }

            CheckChildren(layout, i);

            if (element.Control is not { } control)
            {
                continue;
            }

            if (control.IsInteractive)
            {
                CheckName(layout, i);
            }

            // The rows of a list scroll, and don't have to fit
            if (element.FirstChild == 0 && !element.Style.ScrollsY)
            {
                CheckText(layout, i, control);
            }
        }
    }

    private void CheckName(Layout layout, int index)
    {
        var box = inspector.Describe(layout, index);

        if (box.Name.Length == 0)
        {
            Findings.Unnamed.Add(new LayoutFinding(box, Size.Empty));
        }
    }

    /// <summary>
    /// Finds the children that reach out of a box. In a row or column, one that is too large pushes the next ones out.
    /// So only the child that reaches the furthest counts there.
    /// </summary>
    private void CheckChildren(Layout layout, int index)
    {
        var elements = layout.AllElements;
        ref readonly var parent = ref elements[index];
        var furthest = 0;
        var largest = Size.Empty;

        for (var child = parent.FirstChild; child != 0; child = elements[child].NextSibling)
        {
            var place = elements[child].Place;

            // Skip empty boxes, such as the free space of ui.Space in a full row
            if (!elements[child].IsShown || !place.HasArea())
            {
                continue;
            }

            var missing = GetMissingSize(parent, place);
            var across = parent.IsRow ? missing.Height : missing.Width;

            if (across > 0 && parent.Style.Arrangement != Arrangement.WrappingRow)
            {
                AddReachingOut(layout, child, missing);
            }
            else if (missing.Width + missing.Height > largest.Width + largest.Height)
            {
                furthest = child;
                largest = missing;
            }
        }

        if (furthest != 0)
        {
            AddReachingOut(layout, furthest, largest);
        }
    }

    private void AddReachingOut(Layout layout, int index, Size missingSize)
        => Findings.ReachingOut.Add(new LayoutFinding(inspector.Describe(layout, index), missingSize));

    /// <summary>
    /// Gets by how much a child reaches out of the parent, or over the padding of the parent.
    /// A direction that scrolls or slides counts only when the parent has no size there.
    /// </summary>
    private static Size GetMissingSize(in LayoutElement parent, Rectangle child)
    {
        var area = parent.ContentPlace;

        var width = Math.Max(area.Left - child.Left, 0) + Math.Max(child.Right - area.Right, 0);
        var height = Math.Max(area.Top - child.Top, 0) + Math.Max(child.Bottom - area.Bottom, 0);

        if (parent.Style.SlidesX && area.Width > 0)
        {
            width = 0;
        }

        if (parent.Style.ScrollsY && area.Height > 0)
        {
            height = 0;
        }

        return new Size(width, height);
    }

    private void CheckText(Layout layout, int index, Control control)
    {
        var available = layout.AllElements[index].ContentPlace.Size;
        var needed = control.Measure(available.Width);

        var width = Math.Max(needed.Width - Math.Max(available.Width, 0), 0);
        var height = Math.Max(needed.Height - Math.Max(available.Height, 0), 0);

        // Only IsCut tells of a cut placeholder, which TextField doesn't measure
        if (width == 0 && height == 0 && !control.IsCut)
        {
            return;
        }

        var missing = new Size(width, height);

        if (available.Width <= 0)
        {
            AddSqueezed(layout, index, missing);
            return;
        }

        var finding = new LayoutFinding(inspector.Describe(layout, FindNamed(layout, index)), missing);
        var findings = height == 0 ? Findings.Shortened : Findings.Unreadable;
        findings.Add(finding);
    }

    /// <summary>Adds the outermost box without a width around a text, once for all texts inside.</summary>
    private void AddSqueezed(Layout layout, int index, Size missingSize)
    {
        var elements = layout.AllElements;
        var box = index;

        while (box != 0 && elements[elements[box].Parent].ContentPlace.Width <= 0)
        {
            box = elements[box].Parent;
        }

        if (box != SqueezedBox)
        {
            SqueezedBox = box;
            var described = box == index ? FindNamed(layout, index) : box;
            Findings.Unreadable.Add(new LayoutFinding(inspector.Describe(layout, described), missingSize));
        }
    }

    /// <summary>Finds the control that a text belongs to, such as the tab around the title.</summary>
    /// <returns>Index of the innermost control with a name, or <paramref name="index"/> without one.</returns>
    private int FindNamed(Layout layout, int index)
    {
        for (var i = index; i != 0; i = layout.AllElements[i].Parent)
        {
            if (inspector.Describe(layout, i).Name.Length > 0)
            {
                return i;
            }
        }

        return index;
    }
}
#endif
