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

    /// <summary>Whether the current container arranges elements from left to right.</summary>
    public bool IsInRow => Elements[Container].IsRow;

    /// <summary>Point at the anchor of the last popup, in pixels of the window. A popup that opens grows from there.</summary>
    public Point PopupOrigin { get; private set; }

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
    /// <param name="isBehind">Value of <see cref="LayoutElement.IsBehind"/>. An element inside of such a container has the value anyway.</param>
    /// <returns>Index of the element for <see cref="Enter"/>.</returns>
    public int Add(in LayoutStyle style, Control? control = null, bool isBehind = false)
    {
        var index = Elements.Count;

        // Not for a menu or the body of a dialog, which are as wide as the content
        var isScrollArea = style.ScrollsY && style.Width.Grows;
        var ignoresWidth = style.IgnoresContent || style.SlidesX || isScrollArea;

        Elements.Add(new LayoutElement
        {
            Control = control,
            IsBehind = isBehind || Elements[Container].IsBehind,
            Style = style,
            Gap = Scale.ToPixels(style.Gap),
            LineGap = Scale.ToPixels(style.LineGap ?? style.Gap),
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

    /// <summary>Adds flexible space, which grows along the current container.</summary>
    public void AddSpace()
    {
        var style = IsInRow
            ? new LayoutStyle { Width = Sizing.Grow }
            : new LayoutStyle { Height = Sizing.Grow };

        Add(style);
    }

    /// <summary>Makes an element the current container.</summary>
    public void Enter(int element) => Container = element;

    /// <summary>Returns to the parent of the current container.</summary>
    public void Leave() => Container = Elements[Container].Parent;

    /// <summary>Lays out all elements, and sets the places of the controls.</summary>
    /// <param name="window">Size of the window in pixels.</param>
    public void Calculate(Size window) => Calculate(new Rectangle(Point.Empty, window));

    /// <summary>Lays out all elements in a part of the window, for a dialog.</summary>
    /// <param name="area">Place in pixels of the window, which clips the elements.</param>
    public void Calculate(Rectangle area) => Calculate(area, popupAnchor: null);

    /// <summary>Lays out all elements with the size of their content, for a popup.</summary>
    /// <param name="window">Size of the window in pixels, which clips the popup.</param>
    /// <param name="anchor">
    /// Place in the window that the popup opens below, or above where the popup doesn't fit below.
    /// The popup is never higher than the space on one side, unless the anchor is a single point.
    /// </param>
    public void CalculatePopup(Size window, Rectangle anchor) => Calculate(new Rectangle(Point.Empty, window), anchor);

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

    /// <summary>Gets the X or Y of <see cref="PopupOrigin"/>.</summary>
    /// <param name="start">Usual edge.</param>
    /// <param name="flippedEnd">Opposite edge of a flipped popup.</param>
    /// <param name="position">Left or top edge from <see cref="GetPopupStart"/>.</param>
    /// <param name="size">Size of the popup.</param>
    private static int GetPopupOrigin(int start, int flippedEnd, int position, int size)
    {
        var end = position + size;
        var isFlipped = position < start && end == flippedEnd;

        // A popup that fits on neither side lies around the anchor
        return isFlipped ? end : Math.Clamp(start, position, end);
    }

    private void Calculate(Rectangle area, Rectangle? popupAnchor)
    {
        var elements = CollectionsMarshal.AsSpan(Elements);

        do
        {
            SetSizes(elements, area.Size, popupAnchor);
        }
        while (AddScrollbars(elements));

        elements[0].Horizontal.Position = area.X;
        elements[0].Vertical.Position = area.Y;

        if (popupAnchor is { } anchor)
        {
            var popup = elements[elements[0].FirstChild];
            elements[0].Horizontal.Position = GetPopupStart(anchor.Left, anchor.Right, popup.Horizontal.Size, area.Width);
            elements[0].Vertical.Position = GetPopupStart(anchor.Bottom, anchor.Top, popup.Vertical.Size, area.Height);

            PopupOrigin = new Point(
                GetPopupOrigin(anchor.Left, anchor.Right, elements[0].Horizontal.Position, popup.Horizontal.Size),
                GetPopupOrigin(anchor.Bottom, anchor.Top, elements[0].Vertical.Position, popup.Vertical.Size));
        }

        elements[0].Clip = area;

        SetPlaces(elements, 0, elements.Length);
    }

    /// <summary>
    /// Lays out everything with the heights and places of the running transitions.
    /// <see cref="Calculate(Size)"/> brings the final ones back.
    /// </summary>
    /// <param name="window">Size of the window in pixels.</param>
    /// <returns>Whether a control has moved.</returns>
    public bool CalculatePicture(Size window)
    {
        var elements = CollectionsMarshal.AsSpan(Elements);
        var hasMoved = HasPictureHeights(elements);

        if (hasMoved)
        {
            // Keep HasScrollbar from the final heights, or the widths change twice
            SetSizes(elements, window, popupAnchor: null, isPicture: true);
            SetPlaces(elements, 0, elements.Length);
        }

        for (var i = 0; i < elements.Length; i++)
        {
            if (elements[i].Control is { } control && control.PicturePlace != control.Place)
            {
                MoveTo(elements, i, control.PicturePlace, control.PictureContentWidth);
                hasMoved = true;
            }
        }

        return hasMoved;
    }

    private static bool HasPictureHeights(ReadOnlySpan<LayoutElement> elements)
    {
        foreach (ref readonly var element in elements)
        {
            if (element.Control?.PictureHeightPart != null)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Lays out an element and the content at another place of the same height.</summary>
    /// <param name="elements">All elements.</param>
    /// <param name="index">Index of the element to move.</param>
    /// <param name="place">New place in pixels of the window, which clips the content.</param>
    /// <param name="contentWidth">Width in pixels for which the content is laid out.</param>
    private void MoveTo(Span<LayoutElement> elements, int index, Rectangle place, int contentWidth)
    {
        var end = index + 1;

        while (end < elements.Length && elements[end].Parent >= index)
        {
            end++;
        }

        for (var i = end - 1; i >= index; i--)
        {
            elements[i].IsHidden = false;
            AddUp(elements, i, isHorizontal: true);
        }

        ref var moved = ref elements[index];
        moved.Horizontal.SetFixed(contentWidth);
        moved.Horizontal.Position = place.X;
        moved.Vertical.Position = place.Y;

        for (var i = index; i < end; i++)
        {
            SizeChildren(elements, i, isHorizontal: true);
        }

        SetPlaces(elements, index, index + 1);
        moved.Horizontal.SetFixed(place.Width);
        moved.Control!.SetPlace(moved.Place, moved.ContentPlace, moved.Clip);

        // The place can be too narrow for the content, such as while a new tab grows
        for (var child = moved.FirstChild; child != 0; child = elements[child].NextSibling)
        {
            elements[child].Clip = Rectangle.Intersect(elements[child].Clip, place);
        }

        SetPlaces(elements, index + 1, end);
    }

    /// <summary>Sets the places of the controls from <paramref name="start"/> until <paramref name="end"/>, which is excluded, and arranges the children of each one.</summary>
    private static void SetPlaces(Span<LayoutElement> elements, int start, int end)
    {
        for (var i = start; i < end; i++)
        {
            ref var element = ref elements[i];
            element.IsHidden |= elements[element.Parent].IsHidden;
            element.Control?.IsHiddenByLayout = element.IsHidden;

            if (element.IsHidden)
            {
                element.Control?.SetPlace(Rectangle.Empty, Rectangle.Empty, Rectangle.Empty);
                continue;
            }

            element.Control?.SetPlace(element.Place, element.ContentPlace, element.Clip);
            PlaceChildren(elements, i);
        }
    }

    /// <summary>Adds the space of a scrollbar to each scrolling element with content that is too high or too wide.</summary>
    /// <returns>
    /// Whether all sizes have to be set again. The space stays even when wrapping rows then fit without a scrollbar,
    /// because they only fit at the smaller width.
    /// </returns>
    private bool AddScrollbars(Span<LayoutElement> elements)
    {
        var hasAdded = false;

        foreach (ref var element in elements)
        {
            if (element.Style.ScrollsY && !element.HasScrollbar && (element.Style.KeepsScrollbarSpace || GetContentHeight(elements, in element) > element.Vertical.InnerSize))
            {
                element.HasScrollbar = true;
                element.Horizontal.AddPadding(Scale.ToPixels(Theme.ScrollbarWidth));
                hasAdded = true;
            }

            if (element.Style.ScrollsX && !element.HasBottomScrollbar && Measure(element.Control, int.MaxValue).SmallestWidth > element.Horizontal.Size)
            {
                element.HasBottomScrollbar = true;
                element.Vertical.AddPadding(Scale.ToPixels(Theme.ScrollbarWidth));
                hasAdded = true;
            }
        }

        return hasAdded;
    }

    /// <summary>Gets the height of all children of a column, gaps included. A list has no children, and measures the height of all rows.</summary>
    private static int GetContentHeight(Span<LayoutElement> elements, in LayoutElement column)
    {
        if (column.FirstChild == 0)
        {
            return Measure(column.Control, column.Horizontal.InnerSize).Height;
        }

        return GetSum(elements, column.FirstChild, 0, column.Gap, isHorizontal: false).Size;
    }

    /// <summary>Whether to leave out an element with everything inside. Call for the children first.</summary>
    /// <param name="elements">All elements.</param>
    /// <param name="index">Index of the element.</param>
    /// <param name="isPicture">Whether to keep the content of a group that still closes.</param>
    private static bool IsLeftOut(ReadOnlySpan<LayoutElement> elements, int index, bool isPicture)
    {
        ref readonly var element = ref elements[index];

        if (element.Style.HidesWithoutContent && !HasVisibleChild(elements, element.LastChild))
        {
            return true;
        }

        if (element.Control is not { } control)
        {
            return false;
        }

        var isClosing = isPicture && control.PictureHeightPart != null;
        return control.IsPictureOnly || (control.IsFolded && !isClosing);
    }

    private static bool HasVisibleChild(ReadOnlySpan<LayoutElement> elements, int index)
    {
        for (var child = elements[index].FirstChild; child != 0; child = elements[child].NextSibling)
        {
            if (!elements[child].IsHidden)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Sets the size of all elements.</summary>
    /// <param name="elements">All elements.</param>
    /// <param name="window">Size of the root in pixels.</param>
    /// <param name="popupAnchor">Anchor of a popup, or null.</param>
    /// <param name="isPicture">Whether to use the heights of <see cref="Control.PictureHeightPart"/>.</param>
    private void SetSizes(Span<LayoutElement> elements, Size window, Rectangle? popupAnchor, bool isPicture = false)
    {
        for (var i = elements.Length - 1; i >= 0; i--)
        {
            elements[i].IsHidden = IsLeftOut(elements, i, isPicture);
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

            if (isPicture && elements[i].Control?.PictureHeightPart is { } part)
            {
                elements[i].Vertical.SetFixed((int)MathF.Round(elements[i].Vertical.Size * part));
            }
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
    /// Hidden children don't count, and those with a <see cref="LayoutStyle.HideOrder"/> not for the smallest and unbroken size.
    /// </summary>
    private static (int Size, int SmallestSize, int UnbrokenSize, long LargestSize) GetSum(Span<LayoutElement> elements, int first, int end, int gap, bool isHorizontal)
    {
        // Each child adds a gap, of which there is one less than children
        var size = -gap;
        var smallestSize = -gap;
        var unbrokenSize = -gap;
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

            if (elements[child].Style.HideOrder == 0)
            {
                smallestSize += gap + axis.SmallestSize;
                unbrokenSize += gap + axis.UnbrokenSize;
            }
        }

        return (Math.Max(size, 0), Math.Max(smallestSize, 0), Math.Max(unbrokenSize, 0), Math.Max(largestSize, 0));
    }

    /// <summary>
    /// Finds the maximum of each size of the children from <paramref name="first"/> until <paramref name="end"/>, which is excluded.
    /// The content of a folded group counts, so that the width stays the same.
    /// </summary>
    private static (int Size, int SmallestSize, int UnbrokenSize, long LargestSize) GetMaximum(Span<LayoutElement> elements, int first, int end, bool isHorizontal)
    {
        var size = 0;
        var smallestSize = 0;
        var unbrokenSize = 0;
        var largestSize = 0;

        for (var child = first; child != end; child = elements[child].NextSibling)
        {
            if (elements[child] is { IsHidden: true, Style.HidesWithoutContent: true })
            {
                continue;
            }

            ref var axis = ref GetAxis(elements, child, isHorizontal);

            size = Math.Max(size, axis.Size);
            smallestSize = Math.Max(smallestSize, axis.SmallestSize);
            unbrokenSize = Math.Max(unbrokenSize, axis.UnbrokenSize);
            largestSize = Math.Max(largestSize, axis.LargestSize);
        }

        return (size, smallestSize, unbrokenSize, largestSize);
    }

    /// <summary>Adds up the heights and gaps of all lines in a wrapping row.</summary>
    private static int GetHeightOfLines(Span<LayoutElement> elements, in LayoutElement row)
    {
        var height = 0;
        var first = row.FirstChild;

        while (first != 0)
        {
            var end = GetLineEnd(elements, first);
            var space = first == row.FirstChild ? 0 : row.LineGap;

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

        var isWrapping = element.Style.Arrangement == Arrangement.WrappingRow;

        if (isWrapping && !isHorizontal)
        {
            var height = GetHeightOfLines(elements, in element);
            axis.SetContent(height, height, height, height);
            return;
        }

        if (element.Style.Arrangement == Arrangement.Form && isHorizontal)
        {
            AlignLabels(elements, in element);
        }

        var (size, smallestSize, unbrokenSize, largestSize) = element.IsAlong(isHorizontal)
            ? GetSum(elements, element.FirstChild, 0, element.Gap, isHorizontal)
            : GetMaximum(elements, element.FirstChild, 0, isHorizontal);

        if (isWrapping)
        {
            // Each child can wrap to a separate line
            (_, smallestSize, unbrokenSize, _) = GetMaximum(elements, element.FirstChild, 0, isHorizontal);
        }

        if (element.Style.ScrollsY && isHorizontal)
        {
            // Clip children that can't shrink enough, and not the scrollbar beside them
            smallestSize = 0;
        }

        axis.SetContent(size, smallestSize, unbrokenSize, largestSize);
    }

    /// <summary>Sets the size of an element without children.</summary>
    private static void Measure(ref LayoutElement element, bool isHorizontal)
    {
        if (isHorizontal)
        {
            var measured = Measure(element.Control, int.MaxValue);
            element.Horizontal.SetContent(measured.Width, measured.SmallestWidth, measured.UnbrokenWidth, measured.Width);
        }
        else
        {
            var measured = Measure(element.Control, element.Horizontal.InnerSize);
            element.Vertical.SetContent(measured.Height, measured.Height, measured.Height, measured.Height);
        }
    }

    /// <summary>Measures the content of a control. Without a control or after an error, the size is empty.</summary>
    private static Measurement Measure(Control? control, int width)
        => control?.Call(static (control, width) => control.Measure(width), width, otherwise: default) ?? default;

    /// <summary>Gives the labels of all rows of a form the width of the widest one. Hides the labels when all are empty.</summary>
    private static void AlignLabels(Span<LayoutElement> elements, in LayoutElement form)
    {
        var width = 0;

        for (var row = form.FirstChild; row != 0; row = elements[row].NextSibling)
        {
            var label = elements[row].FirstChild;

            if (elements[label].Style.IsLabel)
            {
                width = Math.Max(width, elements[label].Horizontal.Size);
            }
        }

        for (var row = form.FirstChild; row != 0; row = elements[row].NextSibling)
        {
            var label = elements[row].FirstChild;

            if (elements[label].Style.IsLabel)
            {
                elements[label].Horizontal.SetLabel(width);
                elements[label].IsHidden = width == 0;
                AddUp(elements, row, isHorizontal: true);
            }
        }
    }

    /// <summary>Fixes the width of the labels of a form. Narrows all of them when a row would otherwise be too narrow for the label and the controls.</summary>
    private static void FixLabels(Span<LayoutElement> elements, in LayoutElement form)
    {
        var width = int.MaxValue;

        for (var row = form.FirstChild; row != 0; row = elements[row].NextSibling)
        {
            ref var label = ref elements[elements[row].FirstChild];

            if (label.Style.IsLabel)
            {
                var space = form.Horizontal.InnerSize - elements[row].Horizontal.Padding - elements[row].Gap;
                var controls = GetSum(elements, label.NextSibling, 0, elements[row].Gap, isHorizontal: true);

                // A long label leaves the controls a third of the row, so that they stay usable
                var controlSpace = Math.Max(controls.SmallestSize, Math.Min(controls.Size, space / 3));
                width = Math.Min(width, Math.Max(space - controlSpace, label.Horizontal.SmallestSize));
            }
        }

        for (var row = form.FirstChild; row != 0; row = elements[row].NextSibling)
        {
            ref var label = ref elements[elements[row].FirstChild];

            if (label.Style.IsLabel)
            {
                label.Horizontal.SetFixed(Math.Min(label.Horizontal.Size, width));
            }
        }
    }

    /// <summary>Distributes the size of an element to the children, which start with the size of their content.</summary>
    private void SizeChildren(Span<LayoutElement> elements, int index, bool isHorizontal)
    {
        ref var parent = ref elements[index];
        ref var axis = ref GetAxis(elements, index, isHorizontal);
        var isWrapping = parent.Style.Arrangement == Arrangement.WrappingRow;

        if (isWrapping && isHorizontal)
        {
            BreakLines(elements, in parent);
        }

        if (parent.Style.Arrangement == Arrangement.Row && isHorizontal)
        {
            HideWithoutSliding(elements, in parent);
            HideChildren(elements, in parent);
        }

        if (!isWrapping && parent.IsAlong(isHorizontal))
        {
            SetShares(elements, parent.FirstChild, axis.InnerSize, isHorizontal);
        }

        if (parent.Style.Arrangement == Arrangement.Form && isHorizontal)
        {
            FixLabels(elements, in parent);
        }

        var first = parent.FirstChild;

        while (first != 0)
        {
            var end = GetLineEnd(elements, first);

            if (parent.IsAlong(isHorizontal))
            {
                var freeSpace = axis.InnerSize - GetSum(elements, first, end, parent.Gap, isHorizontal).Size;

                if (freeSpace < 0 && isHorizontal)
                {
                    freeSpace += Collapse(elements, first, end);
                }

                if (freeSpace > 0 && parent.Style.GrowsEvenly && isHorizontal)
                {
                    GrowEvenly(elements, first, freeSpace);
                }
                else if (freeSpace > 0)
                {
                    Grow(elements, first, end, freeSpace, isHorizontal);
                }
                else if (!axis.Clips || axis.IgnoresContent)
                {
                    var missingSpace = Shrink(elements, first, end, -freeSpace, isHorizontal, breaksWords: false);

                    if (parent.Style.ShrinksLastChildLast && isHorizontal)
                    {
                        missingSpace = Shrink(elements, first, FindLast(elements, first), missingSpace, isHorizontal, breaksWords: true);
                    }

                    Shrink(elements, first, end, missingSpace, isHorizontal, breaksWords: true);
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
        var isFirst = true;

        for (var child = row.FirstChild; child != 0; child = elements[child].NextSibling)
        {
            ref var element = ref elements[child];

            if (element.IsHidden)
            {
                continue;
            }

            if (!isFirst)
            {
                width += row.Gap;
                element.StartsLine = width + element.Horizontal.Size > row.Horizontal.InnerSize;
            }

            if (element.StartsLine)
            {
                width = 0;
            }

            width += element.Horizontal.Size;
            isFirst = false;
        }
    }

    /// <summary>Hides the children with <see cref="LayoutStyle.ShowsWhenSiblingSlides"/>, when everything fits into the row without them.</summary>
    private static void HideWithoutSliding(Span<LayoutElement> elements, in LayoutElement row)
    {
        var width = -row.Gap;
        var hasSliding = false;

        for (var child = row.FirstChild; child != 0; child = elements[child].NextSibling)
        {
            ref var element = ref elements[child];

            if (element.Style.ShowsWhenSiblingSlides)
            {
                continue;
            }

            width += row.Gap + element.Horizontal.SmallestSize;

            if (element.Style.SlidesX)
            {
                width += GetSum(elements, element.FirstChild, 0, element.Gap, isHorizontal: true).SmallestSize;
                hasSliding = true;
            }
        }

        var slides = hasSliding && width > row.Horizontal.InnerSize;

        for (var child = row.FirstChild; child != 0; child = elements[child].NextSibling)
        {
            elements[child].IsHidden |= elements[child].Style.ShowsWhenSiblingSlides && !slides;
        }
    }

    /// <summary>
    /// Hides children by their <see cref="LayoutStyle.HideOrder"/>, until the others fit into the row without breaking a word.
    /// With a child that <see cref="LayoutStyle.CollapsesX"/>, the full widths must fit, so that hiding comes first.
    /// A row below <see cref="LayoutStyle.HidesBelowWidth"/> hides the child in any case.
    /// </summary>
    private void HideChildren(Span<LayoutElement> elements, in LayoutElement row)
    {
        var hasCollapsing = false;

        for (var child = row.FirstChild; child != 0; child = elements[child].NextSibling)
        {
            hasCollapsing |= elements[child].Style.CollapsesX;
            elements[child].IsHidden |= row.Horizontal.InnerSize < Scale.ToPixels(elements[child].Style.HidesBelowWidth);
        }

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

                width += row.Gap + (hasCollapsing ? element.Horizontal.Size : element.Horizontal.UnbrokenSize);

                if (element.Style.HideOrder > 0 && (next == 0 || element.Style.HideOrder < elements[next].Style.HideOrder))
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

    /// <summary>Gives the children with a <see cref="LayoutAxis.Share"/> that part of the space.</summary>
    private static void SetShares(Span<LayoutElement> elements, int first, int space, bool isHorizontal)
    {
        for (var child = first; child != 0; child = elements[child].NextSibling)
        {
            ref var axis = ref GetAxis(elements, child, isHorizontal);

            if (axis.Share is { } share)
            {
                axis.SetWanted((int)Math.Round(share * space));
            }
        }
    }

    /// <summary>Gives the children with <see cref="LayoutStyle.CollapsesX"/> their smallest width.</summary>
    /// <returns>Width that this has freed, in pixels.</returns>
    private static int Collapse(Span<LayoutElement> elements, int first, int end)
    {
        var freed = 0;

        for (var child = first; child != end; child = elements[child].NextSibling)
        {
            ref var element = ref elements[child];

            if (element.Style.CollapsesX)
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

    /// <summary>Gives the same part of the free width to each child.</summary>
    private static void GrowEvenly(Span<LayoutElement> elements, int first, int freeSpace)
    {
        var count = 0;

        for (var child = first; child != 0; child = elements[child].NextSibling)
        {
            count++;
        }

        var position = 0;

        for (var child = first; child != 0; child = elements[child].NextSibling)
        {
            ref var axis = ref GetAxis(elements, child, isHorizontal: true);
            axis.Size += GetShare(freeSpace, position, count);
            position++;
        }
    }

    /// <summary>Finds the last sibling of a child.</summary>
    private static int FindLast(ReadOnlySpan<LayoutElement> elements, int child)
    {
        while (elements[child].NextSibling != 0)
        {
            child = elements[child].NextSibling;
        }

        return child;
    }

    /// <summary>Takes missing space from the largest children first, until none is missing or no child can shrink any more.</summary>
    /// <returns>Space that is still missing, in pixels.</returns>
    private int Shrink(Span<LayoutElement> elements, int first, int end, int missingSpace, bool isHorizontal, bool breaksWords)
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
                var limit = breaksWords ? axis.SmallestSize : axis.UnbrokenSize;
                axis.Size = Math.Max(wanted, limit);
                missingSpace -= largest - axis.Size;

                if (axis.Size == limit)
                {
                    Resizable.RemoveAt(i);
                }
            }
        }

        return missingSpace;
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

        if (parent.Style.SlidesX)
        {
            var contentWidth = GetSum(elements, parent.FirstChild, 0, parent.Gap, isHorizontal: true).Size + along.Padding;
            start -= parent.Control!.Call(static (control, width) => control.Slide(width), contentWidth, otherwise: 0);
        }

        if (parent.Style.ScrollsY)
        {
            var contentHeight = GetContentHeight(elements, in parent);
            start -= parent.Control!.Call(static (control, height) => control.ScrollContent(height), contentHeight, otherwise: 0);
        }

        var linePosition = across.Position + across.PaddingStart;
        var first = parent.FirstChild;

        while (first != 0)
        {
            var end = GetLineEnd(elements, first);
            var lineSize = parent.Style.Arrangement == Arrangement.WrappingRow
                ? GetMaximum(elements, first, end, isHorizontal: false).Size
                : across.InnerSize;
            var freeSpace = along.InnerSize - GetSum(elements, first, end, parent.Gap, parent.IsRow).Size;
            var position = start + GetOffset(along.Alignment, freeSpace);

            for (var child = first; child != end; child = elements[child].NextSibling)
            {
                elements[child].Clip = clip;

                if (elements[child].IsHidden)
                {
                    continue;
                }

                ref var childAlong = ref GetAxis(elements, child, parent.IsRow);
                ref var childAcross = ref GetAxis(elements, child, !parent.IsRow);

                if (elements[child].Style.MovesToEndX)
                {
                    position = Math.Max(position, start + along.InnerSize - childAlong.Size);
                }

                childAlong.Position = position;

                if (parent.Style.IsReversed)
                {
                    childAlong.Position = start + along.InnerSize - (position - start) - childAlong.Size;
                }

                childAcross.Position = linePosition + GetOffset(across.Alignment, lineSize - childAcross.Size);

                if (parent.Style.Arrangement != Arrangement.Stack)
                {
                    position += childAlong.Size + parent.Gap;
                }
            }

            linePosition += lineSize + parent.LineGap;
            first = end;
        }
    }

    public static int GetOffset(Alignment alignment, int freeSpace) => alignment switch
    {
        Alignment.Center => Math.Max(freeSpace, 0) / 2,
        Alignment.End => Math.Max(freeSpace, 0),
        _ => 0,
    };

    private static Rectangle GetClipOfChildren(in LayoutElement parent)
    {
        var clip = parent.Clip;

        if (parent.Style.ScrollsY)
        {
            clip.Intersect(parent.ContentPlace);
        }

        // The picture of a sliding child can reach out of the row in a transition
        var fitsSliding = parent.Style.SlidesX && parent.Horizontal.Size == parent.Horizontal.LargestSize;

        if (parent.Horizontal.Clips && !fitsSliding)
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
