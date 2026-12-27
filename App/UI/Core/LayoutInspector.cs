#if DEBUG
using System.Drawing;
using System.Text.Json;
using System.Text.Json.Serialization;
using ValveResourceFormat.UI.Drawing;
using ValveResourceFormat.UI.Text;

namespace ValveResourceFormat.UI.Core;

/// <summary>
/// Describes the boxes of the last painted layout.
/// F12 toggles an overlay that outlines and describes the box under the pointer. Ctrl+C copies the source line of that box.
/// </summary>
/// <param name="ui">Builder of the window.</param>
/// <param name="layout">Layout of the content, whose first element is the window.</param>
/// <param name="popupLayout">Layout of the open popup.</param>
internal sealed class LayoutInspector(Ui ui, Layout layout, Layout popupLayout)
{
    // Sizes in pixels at 100% scale
    private const int LargestLabelWidth = 400;
    private const int LabelDistance = 4;

    /// <summary>Space below and right of the pointer position that the arrow covers.</summary>
    private const int PointerSize = 20;

    private static readonly JsonSerializerOptions NameOptions = new() { Converters = { new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseLower) } };
    private static readonly string[] RoleNames = GetNames<Role>();
    private static readonly string[] ArrangementNames = GetNames<Arrangement>();

    private bool IsShown;

    /// <summary>Outlined boxes, from the one under the pointer to the window. Empty while nothing is outlined.</summary>
    private readonly List<LayoutBox> Outlined = [];

    /// <summary>Box that <see cref="LabelText"/> describes.</summary>
    private LayoutBox LabeledBox;

    private string LabelText = string.Empty;
    private ShapedText? Label;

    /// <summary>Gets the names of all values as in automation.</summary>
    private static string[] GetNames<T>() where T : struct, Enum
        => Array.ConvertAll(Enum.GetValues<T>(), static value => JsonSerializer.SerializeToNode(value, NameOptions)!.GetValue<string>());

    /// <summary>Handles the keys of the overlay, before the content gets the input.</summary>
    /// <returns>Whether the content must not get the input.</returns>
    public bool Handle(in InputEvent input)
    {
        if (input is { Kind: InputKind.KeyPressed, Key: Key.F12, Modifiers: KeyModifiers.None })
        {
            if (!input.IsRepeat)
            {
                IsShown = !IsShown;
            }

            return true;
        }

        var isCopy = input is { Kind: InputKind.KeyPressed, Key: Key.C, Modifiers: KeyModifiers.Ctrl };

        if (isCopy && IsShown && Outlined.Count > 0 && Outlined[0].Source is { } source)
        {
            ui.Copy(source.ToString());
            return true;
        }

        return false;
    }

    /// <summary>Describes the innermost box at a position in pixels of the window.</summary>
    /// <returns>Null outside of the window.</returns>
    public LayoutInspection? Inspect(Point position)
        => Find(position) is { } found ? Inspect(found.Layout, found.Index) : null;

    /// <summary>Describes the box of a control that is not hidden.</summary>
    public LayoutInspection Inspect(Control control) => Inspect(control.IsInPopup ? popupLayout : layout, control.Element);

    private LayoutInspection Inspect(Layout container, int index)
    {
        var around = new List<LayoutBox>();
        AddWithParents(container, index, around);

        var box = around[0];
        around.RemoveAt(0);

        var children = new List<LayoutBox>();

        for (var child = container.AllElements[index].FirstChild; child != 0; child = container.AllElements[child].NextSibling)
        {
            // A hidden child has a size but no place
            if (!container.AllElements[child].IsHidden)
            {
                children.Add(Describe(container, child));
            }
        }

        return new LayoutInspection(box, around, children);
    }

    /// <summary>Finds the topmost and innermost box at a position, also where the box reaches out of its parent.</summary>
    private (Layout Layout, int Index)? Find(Point position)
    {
        // The first element of the popup layout is only the place of the popup
        var popup = FindLast(popupLayout.AllElements, position);

        if (popup > 0)
        {
            return (popupLayout, popup);
        }

        var index = FindLast(layout.AllElements, position);
        return index < 0 ? null : (layout, index);
    }

    /// <summary>Finds the last element that shows at a position.</summary>
    /// <returns>Index of the element, or -1 without one.</returns>
    private static int FindLast(ReadOnlySpan<LayoutElement> elements, Point position)
    {
        for (var i = elements.Length - 1; i >= 0; i--)
        {
            if (elements[i].Place.Contains(position) && elements[i].Clip.Contains(position))
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>Adds the descriptions of a box and of all boxes around, up to the window.</summary>
    private void AddWithParents(Layout container, int index, List<LayoutBox> boxes)
    {
        while (index != 0)
        {
            boxes.Add(Describe(container, index));
            index = container.AllElements[index].Parent;
        }

        // A popup lies directly in the window
        boxes.Add(Describe(layout, 0));
    }

    private LayoutBox Describe(Layout container, int index)
    {
        ref readonly var element = ref container.AllElements[index];
        var window = layout.AllElements[0].Place;
        var parent = element.Parent == 0 ? window : container.AllElements[element.Parent].Place;

        return new LayoutBox(GetKind(element, index), element, parent, window, ui.Scale);
    }

    private static string GetKind(in LayoutElement element, int index)
    {
        if (index == 0)
        {
            return "window";
        }

        return element.Control is { } control ? RoleNames[(int)control.Role] : ArrangementNames[(int)element.Arrangement];
    }

    /// <summary>Paints the overlay. Call after all layers.</summary>
    public void Paint(Painter painter)
    {
        Outlined.Clear();

        if (!IsShown || ui.Pointer is not { } pointer || Find(pointer) is not { } found)
        {
            return;
        }

        AddWithParents(found.Layout, found.Index, Outlined);

        var window = Outlined[^1].Place;
        painter.ReplaceClip(window);

        for (var i = Outlined.Count - 1; i > 0; i--)
        {
            PaintOutline(painter, Outlined[i], window, alpha: 96);
        }

        PaintOutline(painter, Outlined[0], window, alpha: 255);
        PaintLabel(painter, Outlined[0], pointer, window);
    }

    /// <summary>Outlines the part of a box in the window, in red when the box reaches out.</summary>
    private static void PaintOutline(Painter painter, in LayoutBox box, Rectangle window, int alpha)
    {
        var theme = Theme.Current;
        var color = box.ReachesOutOfWindow || box.ReachesOutOfParent ? theme.ControlBoxHighlightCloseButton : theme.Accent;

        painter.Border(Rectangle.Intersect(box.Place, window), Color.FromArgb(alpha, color));
    }

    private void PaintLabel(Painter painter, in LayoutBox box, Point pointer, Rectangle window)
    {
        if (box != LabeledBox)
        {
            LabeledBox = box;
            LabelText = box.ToString();
        }

        Label = painter.Shape(LabelText, Label);

        var fontSize = ui.Scale.ToFontPixels(Theme.GetFontSize(TextSize.Small));
        var padding = ui.Scale.ToPixels(Theme.Spacing);
        var text = Label.Measure(fontSize, int.MaxValue);
        var width = Math.Min(text.Width + padding * 2, Math.Min(ui.Scale.ToPixels(LargestLabelWidth), window.Width));
        var place = GetLabelPlace(new Size(width, text.Height + padding * 2), box.Place, pointer, window);

        var theme = Theme.Current;

        painter.Shadow(place, Theme.FrameRadius);
        painter.Box(place, theme.AppSoft, Theme.FrameRadius);
        painter.Border(place, theme.FrameLine, radius: Theme.FrameRadius);
        painter.Text(Rectangle.Inflate(place, -padding, -padding), Label, fontSize, theme.Contrast);
    }

    /// <summary>Places the label in the window, beside the box if there is space, else beside the pointer.</summary>
    private Rectangle GetLabelPlace(Size label, Rectangle box, Point pointer, Rectangle window)
    {
        var distance = ui.Scale.ToPixels(LabelDistance);
        var arrowSize = ui.Scale.ToPixels(PointerSize);

        var arrow = new Rectangle(pointer, new Size(arrowSize, arrowSize));
        var shownBox = Rectangle.Union(Rectangle.Intersect(box, window), arrow);

        var place = FindPlaceBeside(Rectangle.Inflate(shownBox, distance, distance), label, pointer, window)
            ?? FindPlaceBeside(Rectangle.Inflate(arrow, distance, distance), label, pointer, window);

        if (place != null)
        {
            return place.Value;
        }

        // The arrow covers a part of a wide label in a small window
        var left = Layout.GetPopupStart(pointer.X, pointer.X, label.Width, window.Width);
        var top = Layout.GetPopupStart(pointer.Y + arrowSize, pointer.Y - distance, label.Height, window.Height);
        return new Rectangle(new Point(left, top), label);
    }

    /// <summary>Finds a place for the label on one side of a covered area, close to the pointer.</summary>
    /// <returns>Null when no side has enough space in the window.</returns>
    private static Rectangle? FindPlaceBeside(Rectangle covered, Size label, Point pointer, Rectangle window)
    {
        var left = Layout.GetPopupStart(pointer.X, pointer.X, label.Width, window.Width);
        var top = Layout.GetPopupStart(pointer.Y, pointer.Y, label.Height, window.Height);

        var below = new Point(left, covered.Bottom);
        var above = new Point(left, covered.Top - label.Height);
        var right = new Point(covered.Right, top);
        var before = new Point(covered.Left - label.Width, top);

        // Begin with the long sides, which are closer to the pointer
        ReadOnlySpan<Point> corners = covered.Height > covered.Width ? [right, before, below, above] : [below, above, right, before];

        foreach (var corner in corners)
        {
            var place = new Rectangle(corner, label);

            if (window.Contains(place))
            {
                return place;
            }
        }

        return null;
    }
}
#endif
