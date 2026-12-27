// Altered version of the layout algorithm of Clay 0.14, ported to C#: https://github.com/nicbarker/clay

using System.Drawing;
using System.Runtime.InteropServices;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.UI.Core;

/// <summary>
/// Computes the place of each control: all widths, then the heights at the final widths, then the positions.
/// Keeps no state between builds.
/// </summary>
internal sealed class Layout
{
    /// <summary>All elements in the order of adding, so parents come before children.</summary>
    private readonly List<LayoutElement> Elements = [];

    /// <summary>Indices of the children in a line that can still grow or shrink.</summary>
    private readonly List<int> Resizable = [];

#if DEBUG
    /// <inheritdoc cref="Elements"/>
    public ReadOnlySpan<LayoutElement> AllElements => CollectionsMarshal.AsSpan(Elements);
#endif

    private Scale Scale;

    /// <summary>Index of the container that gets the next element.</summary>
    private int Container;

    /// <summary>Removes all elements, and adds a column that fills the window.</summary>
    public void Begin(Scale scale)
    {
        Scale = scale;
        Container = 0;
        Elements.Clear();
        Elements.Add(new LayoutElement());
    }

    /// <summary>Adds an element at the end of the current container.</summary>
    /// <param name="style">Sizes and arrangement of the element.</param>
    /// <param name="control">Control that gets the place of the element. Measured only without children.</param>
    /// <returns>Index of the element for <see cref="Enter"/>.</returns>
    public int Add(in LayoutStyle style, Control? control = null)
    {
        var index = Elements.Count;
        var ignoresWidth = style.IgnoresContent || style.SlidesX;

        Elements.Add(new LayoutElement
        {
            Control = control,
            Arrangement = style.Arrangement,
            IsLabel = style.IsLabel,
            Slides = style.SlidesX,
            Scrolls = style.ScrollsY,
            Collapses = style.CollapsesX,
            HideOrder = style.HideOrder,
            MovesToEnd = style.MovesToEndX,
            Gap = Scale.ToPixels(style.Gap),
            Parent = Container,
            Horizontal = new LayoutAxis(style.Width, style.Padding.Left, style.Padding.Right, style.AlignX, style.ClipsX, ignoresWidth, Scale),
            Vertical = new LayoutAxis(style.Height, style.Padding.Top, style.Padding.Bottom, style.AlignY, style.ClipsY || style.ScrollsY, style.IgnoresContent, Scale),
        });

        var elements = CollectionsMarshal.AsSpan(Elements);
        ref var parent = ref elements[Container];

        if (parent.FirstChild == 0)
        {
            parent.FirstChild = index;
        }
        else
        {
            elements[parent.LastChild].NextSibling = index;
        }

        parent.LastChild = index;
        return index;
    }

#if DEBUG
    /// <summary>Sets <see cref="LayoutElement.Source"/> of the last added element.</summary>
    public void SetSource(string file, int line) => CollectionsMarshal.AsSpan(Elements)[^1].Source = new SourceLine(file, line);
#endif

    /// <summary>Makes an element the current container.</summary>
    public void Enter(int element) => Container = element;

    /// <summary>Returns to the parent of the current container.</summary>
    public void Leave() => Container = Elements[Container].Parent;

    /// <summary>Lays out all elements, and sets the places of the controls.</summary>
    /// <param name="window">Size of the window in pixels.</param>
    public void Calculate(Size window) => Calculate(window, popupAnchor: null);

    /// <summary>Lays out all elements with the size of their content, for a popup.</summary>
    /// <param name="window">Size of the window in pixels, which clips the popup.</param>
    /// <param name="anchor">
    /// Place in the window that the popup opens below, or above where the popup doesn't fit below.
    /// The popup is never higher than the space on one side, unless the anchor is a single point.
    /// </param>
    public void CalculatePopup(Size window, Rectangle anchor) => Calculate(window, anchor);

    /// <summary>Gets the width in pixels that an element never shrinks below, as of the last calculation.</summary>
    public int GetSmallestWidth(int element) => Elements[element].Horizontal.SmallestSize;

    /// <summary>Gets the left or top edge of a popup, so that the popup stays inside of the window.</summary>
    /// <param name="start">Usual edge.</param>
    /// <param name="flippedEnd">Opposite edge of a popup that doesn't fit at <paramref name="start"/>.</param>
    /// <param name="size">Size of the popup.</param>
    /// <param name="available">Size of the window.</param>
    public static int GetPopupStart(int start, int flippedEnd, int size, int available)
    {
        var flippedStart = flippedEnd - size;

        if (start + size > available && flippedStart >= 0)
        {
            start = flippedStart;
        }

        // The anchor can be outside, such as a tab that is scrolled out of view
        return Math.Max(Math.Min(start, available - size), 0);
    }

    private void Calculate(Size window, Rectangle? popupAnchor)
    {
        var elements = CollectionsMarshal.AsSpan(Elements);

        do
        {
            SetSizes(elements, window, popupAnchor);
        }
        while (AddScrollbars(elements));

        if (popupAnchor is { } anchor)
        {
            var popup = elements[elements[0].FirstChild];
            elements[0].Horizontal.Position = GetPopupStart(anchor.Left, anchor.Right, popup.Horizontal.Size, window.Width);
            elements[0].Vertical.Position = GetPopupStart(anchor.Bottom, anchor.Top, popup.Vertical.Size, window.Height);
        }

        elements[0].Clip = new Rectangle(Point.Empty, window);

        for (var i = 0; i < elements.Length; i++)
        {
            ref var element = ref elements[i];
            element.IsHidden |= elements[element.Parent].IsHidden;
            element.Control?.IsHidden = element.IsHidden;

            if (element.IsHidden)
            {
                element.Control?.SetPlace(Rectangle.Empty, Rectangle.Empty, Rectangle.Empty);
                continue;
            }

            element.Control?.SetPlace(element.Place, element.ContentPlace, element.Clip);
            PlaceChildren(elements, i);
        }
    }

    /// <summary>Adds the space of a scrollbar to each element that scrolls and has children that are too high.</summary>
    /// <returns>Whether all sizes have to be set again. Narrower text gets higher, so no scrollbar ever becomes unnecessary.</returns>
    private bool AddScrollbars(Span<LayoutElement> elements)
    {
        var hasAdded = false;

        foreach (ref var element in elements)
        {
            if (element.Scrolls && !element.HasScrollbar && GetContentHeight(elements, in element) > element.Vertical.InnerSize)
            {
                element.HasScrollbar = true;
                element.Horizontal.AddPadding(Scale.ToPixels(Theme.ScrollbarWidth));
                hasAdded = true;
            }
        }

        return hasAdded;
    }

    /// <summary>Gets the height of all children of a column, gaps included.</summary>
    private static int GetContentHeight(Span<LayoutElement> elements, in LayoutElement column)
        => GetSum(elements, column.FirstChild, 0, column.Gap, isHorizontal: false).Size;

    /// <summary>Sets the final size of all elements.</summary>
    private void SetSizes(Span<LayoutElement> elements, Size window, Rectangle? popupAnchor)
    {
        for (var i = elements.Length - 1; i >= 0; i--)
        {
            elements[i].IsHidden = false;
            AddUp(elements, i, isHorizontal: true);
        }

        if (popupAnchor == null)
        {
            elements[0].Horizontal.SetFixed(window.Width);
        }
        else
        {
            // In a narrow window, cut the texts and not the popup
            var popupWidth = elements[elements[0].FirstChild].Horizontal.Size;
            elements[0].Horizontal.SetFixed(Math.Min(popupWidth, window.Width));
        }

        for (var i = 0; i < elements.Length; i++)
        {
            SizeChildren(elements, i, isHorizontal: true);
        }

        for (var i = elements.Length - 1; i >= 0; i--)
        {
            AddUp(elements, i, isHorizontal: false);
        }

        if (popupAnchor is { } anchor)
        {
            // A menu below its title must not cover the title, or the release of the mouse would choose an item
            var largestHeight = anchor.Height == 0 ? window.Height : Math.Max(anchor.Top, window.Height - anchor.Bottom);
            var popupHeight = elements[elements[0].FirstChild].Vertical.Size;
            elements[0].Vertical.SetFixed(Math.Min(popupHeight, largestHeight));
        }
        else
        {
            elements[0].Vertical.SetFixed(window.Height);
        }

        for (var i = 0; i < elements.Length; i++)
        {
            SizeChildren(elements, i, isHorizontal: false);
        }
    }

    private static ref LayoutAxis GetAxis(Span<LayoutElement> elements, int index, bool isHorizontal)
    {
        ref var element = ref elements[index];
        return ref isHorizontal ? ref element.Horizontal : ref element.Vertical;
    }

    /// <summary>Finds the first child of the next line in a wrapping row, or 0 after the last line. Other containers have a single line.</summary>
    private static int GetLineEnd(ReadOnlySpan<LayoutElement> elements, int first)
    {
        var child = elements[first].NextSibling;

        while (child != 0 && !elements[child].StartsLine)
        {
            child = elements[child].NextSibling;
        }

        return child;
    }

    /// <summary>
    /// Adds up the sizes and gaps of the children from <paramref name="first"/> until <paramref name="end"/>, which is excluded.
    /// Hidden children don't count, and those with a <see cref="LayoutElement.HideOrder"/> not for the smallest size.
    /// </summary>
    private static (int Size, int SmallestSize, long LargestSize) GetSum(Span<LayoutElement> elements, int first, int end, int gap, bool isHorizontal)
    {
        // Each child adds a gap, of which there is one less than children
        var size = -gap;
        var smallestSize = -gap;
        var largestSize = (long)-gap;

        for (var child = first; child != end; child = elements[child].NextSibling)
        {
            if (elements[child].IsHidden)
            {
                continue;
            }

            ref var axis = ref GetAxis(elements, child, isHorizontal);

            size += gap + axis.Size;
            largestSize += gap + (long)axis.LargestSize;

            if (elements[child].HideOrder == 0)
            {
                smallestSize += gap + axis.SmallestSize;
            }
        }

        return (Math.Max(size, 0), Math.Max(smallestSize, 0), Math.Max(largestSize, 0));
    }

    /// <summary>Finds the maximum of each size of the children from <paramref name="first"/> until <paramref name="end"/>, which is excluded.</summary>
    private static (int Size, int SmallestSize, long LargestSize) GetMaximum(Span<LayoutElement> elements, int first, int end, bool isHorizontal)
    {
        var size = 0;
        var smallestSize = 0;
        var largestSize = 0;

        for (var child = first; child != end; child = elements[child].NextSibling)
        {
            ref var axis = ref GetAxis(elements, child, isHorizontal);

            size = Math.Max(size, axis.Size);
            smallestSize = Math.Max(smallestSize, axis.SmallestSize);
            largestSize = Math.Max(largestSize, axis.LargestSize);
        }

        return (size, smallestSize, largestSize);
    }

    /// <summary>Adds up the heights and gaps of all lines in a wrapping row.</summary>
    private static int GetHeightOfLines(Span<LayoutElement> elements, in LayoutElement row)
    {
        var height = 0;
        var first = row.FirstChild;

        while (first != 0)
        {
            var end = GetLineEnd(elements, first);
            var space = first == row.FirstChild ? 0 : row.Gap;

            height += space + GetMaximum(elements, first, end, isHorizontal: false).Size;
            first = end;
        }

        return height;
    }

    /// <summary>Sets the size of an element from the content. The children must have a size already.</summary>
    private static void AddUp(Span<LayoutElement> elements, int index, bool isHorizontal)
    {
        AddUpContent(elements, index, isHorizontal);

        if (isHorizontal && elements[index].Control?.WantedWidth is { } width)
        {
            elements[index].Horizontal.SetWanted(width);
        }
    }

    private static void AddUpContent(Span<LayoutElement> elements, int index, bool isHorizontal)
    {
        ref var element = ref elements[index];
        ref var axis = ref GetAxis(elements, index, isHorizontal);

        if (element.FirstChild == 0)
        {
            Measure(ref element, isHorizontal);
            return;
        }

        var isWrapping = element.Arrangement == Arrangement.WrappingRow;

        if (isWrapping && !isHorizontal)
        {
            var height = GetHeightOfLines(elements, in element);
            axis.SetContent(height, height, height);
            return;
        }

        if (element.Arrangement == Arrangement.Form && isHorizontal)
        {
            AlignLabels(elements, in element);
        }

        var (size, smallestSize, largestSize) = element.IsRow == isHorizontal
            ? GetSum(elements, element.FirstChild, 0, element.Gap, isHorizontal)
            : GetMaximum(elements, element.FirstChild, 0, isHorizontal);

        if (isWrapping)
        {
            // Each child can wrap to a separate line
            smallestSize = GetMaximum(elements, element.FirstChild, 0, isHorizontal).SmallestSize;
        }

        axis.SetContent(size, smallestSize, largestSize);
    }

    /// <summary>Sets the size of an element without children.</summary>
    private static void Measure(ref LayoutElement element, bool isHorizontal)
    {
        if (isHorizontal)
        {
            var measured = Measure(element.Control, int.MaxValue);
            element.Horizontal.SetContent(measured.Width, measured.SmallestWidth, measured.Width);
        }
        else
        {
            var measured = Measure(element.Control, element.Horizontal.InnerSize);
            element.Vertical.SetContent(measured.Height, measured.Height, measured.Height);
        }
    }

    /// <summary>Measures the content of a control. Without a control or after an error, the size is empty.</summary>
    private static Measurement Measure(Control? control, int width)
    {
        try
        {
            return control?.Measure(width) ?? default;
        }
        catch (Exception e) when (control!.Page!.TryHandle(e))
        {
            return default;
        }
    }

    /// <summary>Gives the labels of all rows of a form the width of the widest one. Hides the labels when all are empty.</summary>
    private static void AlignLabels(Span<LayoutElement> elements, in LayoutElement form)
    {
        var width = 0;

        for (var row = form.FirstChild; row != 0; row = elements[row].NextSibling)
        {
            var label = elements[row].FirstChild;

            if (elements[label].IsLabel)
            {
                width = Math.Max(width, elements[label].Horizontal.Size);
            }
        }

        for (var row = form.FirstChild; row != 0; row = elements[row].NextSibling)
        {
            var label = elements[row].FirstChild;

            if (elements[label].IsLabel)
            {
                elements[label].Horizontal.SetFixed(width);
                elements[label].IsHidden = width == 0;
                AddUp(elements, row, isHorizontal: true);
            }
        }
    }

    /// <summary>Distributes the size of an element to the children, which start with the size of their content.</summary>
    private void SizeChildren(Span<LayoutElement> elements, int index, bool isHorizontal)
    {
        ref var parent = ref elements[index];
        ref var axis = ref GetAxis(elements, index, isHorizontal);
        var isWrapping = parent.Arrangement == Arrangement.WrappingRow;

        if (isWrapping && isHorizontal)
        {
            BreakLines(elements, in parent);
        }

        if (parent.Arrangement == Arrangement.Row && isHorizontal)
        {
            HideChildren(elements, in parent);
        }

        var first = parent.FirstChild;

        while (first != 0)
        {
            var end = GetLineEnd(elements, first);

            if (parent.IsRow == isHorizontal)
            {
                var freeSpace = axis.InnerSize - GetSum(elements, first, end, parent.Gap, isHorizontal).Size;

                if (freeSpace < 0 && isHorizontal)
                {
                    freeSpace += Collapse(elements, first, end);
                }

                if (freeSpace > 0)
                {
                    Grow(elements, first, end, freeSpace, isHorizontal);
                }
                else if (!axis.Clips || axis.IgnoresContent)
                {
                    Shrink(elements, first, end, -freeSpace, isHorizontal);
                }
            }
            else
            {
                var largest = GetMaximum(elements, first, end, isHorizontal).Size;
                var space = isWrapping ? largest : axis.InnerSize;

                if (axis.Clips && !axis.IgnoresContent)
                {
                    space = Math.Max(space, largest);
                }

                SizeAcross(elements, first, end, space, isHorizontal);
            }

            first = end;
        }
    }

    /// <summary>Starts a new line before each child that doesn't fit into the current line.</summary>
    private static void BreakLines(Span<LayoutElement> elements, in LayoutElement row)
    {
        var width = 0;

        for (var child = row.FirstChild; child != 0; child = elements[child].NextSibling)
        {
            ref var element = ref elements[child];

            if (child != row.FirstChild)
            {
                width += row.Gap;
                element.StartsLine = width + element.Horizontal.Size > row.Horizontal.InnerSize;
            }

            if (element.StartsLine)
            {
                width = 0;
            }

            width += element.Horizontal.Size;
        }
    }

    /// <summary>Hides children by their <see cref="LayoutElement.HideOrder"/>, until the smallest widths of the others fit into the row.</summary>
    private static void HideChildren(Span<LayoutElement> elements, in LayoutElement row)
    {
        while (true)
        {
            var width = -row.Gap;
            var next = 0;

            for (var child = row.FirstChild; child != 0; child = elements[child].NextSibling)
            {
                ref var element = ref elements[child];

                if (element.IsHidden)
                {
                    continue;
                }

                width += row.Gap + element.Horizontal.SmallestSize;

                if (element.HideOrder > 0 && (next == 0 || element.HideOrder < elements[next].HideOrder))
                {
                    next = child;
                }
            }

            if (next == 0 || width <= row.Horizontal.InnerSize)
            {
                return;
            }

            elements[next].IsHidden = true;
        }
    }

    /// <summary>Gives the children with <see cref="LayoutElement.Collapses"/> their smallest width.</summary>
    /// <returns>Width that this has freed, in pixels.</returns>
    private static int Collapse(Span<LayoutElement> elements, int first, int end)
    {
        var freed = 0;

        for (var child = first; child != end; child = elements[child].NextSibling)
        {
            ref var element = ref elements[child];

            if (element.Collapses)
            {
                freed += element.Horizontal.Size - element.Horizontal.SmallestSize;
                element.Horizontal.SetFixed(element.Horizontal.SmallestSize);
            }
        }

        return freed;
    }

    /// <summary>Gives free space to the smallest children first, until none is left or no child can grow any more.</summary>
    private void Grow(Span<LayoutElement> elements, int first, int end, int freeSpace, bool isHorizontal)
    {
        Resizable.Clear();

        for (var child = first; child != end; child = elements[child].NextSibling)
        {
            ref var axis = ref GetAxis(elements, child, isHorizontal);

            if (axis.Size < axis.LargestSize && !elements[child].IsHidden)
            {
                Resizable.Add(child);
            }
        }

        while (freeSpace > 0 && Resizable.Count > 0)
        {
            var smallest = int.MaxValue;
            var secondSmallest = int.MaxValue;
            var smallestCount = 0;

            foreach (var child in Resizable)
            {
                var size = GetAxis(elements, child, isHorizontal).Size;

                if (size < smallest)
                {
                    secondSmallest = smallest;
                    smallest = size;
                    smallestCount = 0;
                }

                if (size == smallest)
                {
                    smallestCount++;
                }
                else
                {
                    secondSmallest = Math.Min(secondSmallest, size);
                }
            }

            var shared = (int)Math.Min(freeSpace, (long)(secondSmallest - smallest) * smallestCount);
            var position = smallestCount;

            for (var i = Resizable.Count - 1; i >= 0; i--)
            {
                ref var axis = ref GetAxis(elements, Resizable[i], isHorizontal);

                if (axis.Size != smallest)
                {
                    continue;
                }

                position--;
                var wanted = smallest + GetShare(shared, position, smallestCount);
                axis.Size = Math.Min(wanted, axis.LargestSize);
                freeSpace -= axis.Size - smallest;

                if (axis.Size == axis.LargestSize)
                {
                    Resizable.RemoveAt(i);
                }
            }
        }
    }

    /// <summary>Takes missing space from the largest children first, until none is missing or no child can shrink any more.</summary>
    private void Shrink(Span<LayoutElement> elements, int first, int end, int missingSpace, bool isHorizontal)
    {
        Resizable.Clear();

        for (var child = first; child != end; child = elements[child].NextSibling)
        {
            if (!elements[child].IsHidden)
            {
                Resizable.Add(child);
            }
        }

        while (missingSpace > 0 && Resizable.Count > 0)
        {
            var largest = 0;
            var secondLargest = 0;
            var largestCount = 0;

            foreach (var child in Resizable)
            {
                var size = GetAxis(elements, child, isHorizontal).Size;

                if (size > largest)
                {
                    secondLargest = largest;
                    largest = size;
                    largestCount = 0;
                }

                if (size == largest)
                {
                    largestCount++;
                }
                else
                {
                    secondLargest = Math.Max(secondLargest, size);
                }
            }

            var shared = (int)Math.Min(missingSpace, (long)(largest - secondLargest) * largestCount);
            var position = largestCount;

            for (var i = Resizable.Count - 1; i >= 0; i--)
            {
                ref var axis = ref GetAxis(elements, Resizable[i], isHorizontal);

                if (axis.Size != largest)
                {
                    continue;
                }

                position--;
                var wanted = largest - GetShare(shared, position, largestCount);
                axis.Size = Math.Max(wanted, axis.SmallestSize);
                missingSpace -= largest - axis.Size;

                if (axis.Size == axis.SmallestSize)
                {
                    Resizable.RemoveAt(i);
                }
            }
        }
    }

    /// <summary>Gets the pixels for one of several equal children. All shares add up to exactly <paramref name="shared"/>.</summary>
    private static int GetShare(int shared, int position, int count)
        => (int)((long)shared * (position + 1) / count - (long)shared * position / count);

    /// <summary>Fits each child of a line into the space on the cross axis.</summary>
    private static void SizeAcross(Span<LayoutElement> elements, int first, int end, int space, bool isHorizontal)
    {
        for (var child = first; child != end; child = elements[child].NextSibling)
        {
            ref var axis = ref GetAxis(elements, child, isHorizontal);
            axis.Size = Math.Max(axis.SmallestSize, Math.Min(axis.LargestSize, space));
        }
    }

    /// <summary>Places the children of an element. The element must have a place already.</summary>
    private static void PlaceChildren(Span<LayoutElement> elements, int index)
    {
        ref var parent = ref elements[index];
        ref var along = ref GetAxis(elements, index, parent.IsRow);
        ref var across = ref GetAxis(elements, index, !parent.IsRow);

        var clip = GetClipOfChildren(in parent);
        var start = along.Position + along.PaddingStart;

        if (parent.Slides)
        {
            var contentWidth = GetSum(elements, parent.FirstChild, 0, parent.Gap, isHorizontal: true).Size + along.Padding;
            var slide = parent.Control!.Slide(contentWidth);

            start -= slide.Offset;
            clip.Intersect(clip with { X = along.Position, Width = slide.VisibleWidth });
        }

        if (parent.Scrolls)
        {
            start -= parent.Control!.ScrollContent(GetContentHeight(elements, in parent));
        }

        var linePosition = across.Position + across.PaddingStart;
        var first = parent.FirstChild;

        while (first != 0)
        {
            var end = GetLineEnd(elements, first);
            var lineSize = parent.Arrangement == Arrangement.WrappingRow
                ? GetMaximum(elements, first, end, isHorizontal: false).Size
                : across.InnerSize;
            var freeSpace = along.InnerSize - GetSum(elements, first, end, parent.Gap, parent.IsRow).Size;
            var position = start + GetOffset(along.Alignment, freeSpace);

            for (var child = first; child != end; child = elements[child].NextSibling)
            {
                if (elements[child].IsHidden)
                {
                    continue;
                }

                ref var childAlong = ref GetAxis(elements, child, parent.IsRow);
                ref var childAcross = ref GetAxis(elements, child, !parent.IsRow);

                if (elements[child].MovesToEnd)
                {
                    position = Math.Max(position, start + along.InnerSize - childAlong.Size);
                }

                childAlong.Position = position;
                childAcross.Position = linePosition + GetOffset(across.Alignment, lineSize - childAcross.Size);
                elements[child].Clip = clip;

                position += childAlong.Size + parent.Gap;
            }

            linePosition += lineSize + parent.Gap;
            first = end;
        }
    }

    private static int GetOffset(Alignment alignment, int freeSpace) => alignment switch
    {
        Alignment.Center => Math.Max(freeSpace, 0) / 2,
        Alignment.End => Math.Max(freeSpace, 0),
        _ => 0,
    };

    private static Rectangle GetClipOfChildren(in LayoutElement parent)
    {
        var clip = parent.Clip;

        if (parent.Scrolls)
        {
            clip.Intersect(parent.ContentPlace);
        }

        if (parent.Horizontal.Clips)
        {
            clip.Intersect(new Rectangle(parent.Horizontal.Position, clip.Y, parent.Horizontal.Size, clip.Height));
        }

        if (parent.Vertical.Clips)
        {
            clip.Intersect(new Rectangle(clip.X, parent.Vertical.Position, clip.Width, parent.Vertical.Size));
        }

        return clip;
    }
}
