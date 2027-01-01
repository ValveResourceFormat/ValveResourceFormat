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
    public LayoutInspection Inspect(Control control)
    {
        var contentLayout = control.Dialog?.Layout ?? layout;
        var container = control.IsInPopup ? popupLayout : contentLayout;
        return Inspect(container, control.Element);
    }

    /// <summary>Searches the content, the dialogs and the open popup for mistakes.</summary>
    public LayoutFindings Check()
    {
        var checker = new LayoutChecker(this);
        checker.Check(layout);

        foreach (var dialog in ui.Layers.Dialogs)
        {
            checker.Check(dialog.Layout);
        }

        checker.Check(popupLayout);
        return checker.Findings;
    }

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
            if (container.AllElements[child].IsShown)
            {
                children.Add(Describe(container, child));
            }
        }

        return new LayoutInspection(box, around, children);
    }

    /// <summary>
    /// Finds the topmost and innermost box at a position, also where the box reaches out of its parent.
    /// The icon and text of a control, such as a menu item or tab, count as the control.
    /// </summary>
    private (Layout Layout, int Index)? Find(Point position)
    {
        // The first element of the popup layout is only the place of the popup
        var popup = FindLast(popupLayout.AllElements, position);

        if (popup > 0)
        {
            return (popupLayout, popup);
        }

        for (var i = ui.Layers.Dialogs.Count - 1; i >= 0; i--)
        {
            var dialog = ui.Layers.Dialogs[i];

            if (dialog.Frame!.Place.Contains(position))
            {
                return (dialog.Layout, FindLast(dialog.Layout.AllElements, position));
            }
        }

        var index = FindLast(layout.AllElements, position);
        return index < 0 ? null : (layout, index);
    }

    /// <summary>Finds the last element that shows at a position, first among those in a <see cref="Control.IsRaised"/> control.</summary>
    /// <returns>Index of the element, or -1 without one.</returns>
    private static int FindLast(ReadOnlySpan<LayoutElement> elements, Point position)
    {
        var raised = FindLast(elements, position, isRaised: true);
        return raised >= 0 ? raised : FindLast(elements, position, isRaised: false);
    }

    private static int FindLast(ReadOnlySpan<LayoutElement> elements, Point position, bool isRaised)
    {
        for (var i = elements.Length - 1; i >= 0; i--)
        {
            // A hidden element has a size but no place
            var isShown = elements[i].IsShown && elements[i].Place.Contains(position) && elements[i].Clip.Contains(position);

            if (isShown && IsRaised(elements, i) == isRaised)
            {
                return IsPart(elements[i]) ? ((Control)elements[i].Control!.Parent!).Element : i;
            }
        }

        return -1;
    }

    /// <summary>Whether an element is painted above the others, as the control that it belongs to.</summary>
    private static bool IsRaised(ReadOnlySpan<LayoutElement> elements, int index)
    {
        while (index > 0 && elements[index].Control == null)
        {
            index = elements[index].Parent;
        }

        return elements[index].Control is { IsRaised: true };
    }

    /// <summary>Whether an element is the icon or text of a control. What a view puts into a scroll area is not.</summary>
    private static bool IsPart(in LayoutElement element)
    {
        if (element.FirstChild != 0 || element.Control is not { IsInteractive: false } control)
        {
            return false;
        }

        return control.Parent is Control { IsInteractive: true } and not ScrollArea;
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

    public LayoutBox Describe(Layout container, int index)
    {
        ref readonly var element = ref container.AllElements[index];
        var window = layout.AllElements[0].Place;
        var parent = element.Parent == 0 ? window : container.AllElements[element.Parent].ContentPlace;

        return new LayoutBox(GetKind(element, index), element, parent, window, ui.Scale);
    }

    private static string GetKind(in LayoutElement element, int index)
    {
        if (index == 0)
        {
            return "window";
        }

        return element.Control is { } control ? RoleNames[(int)control.Role] : ArrangementNames[(int)element.Style.Arrangement];
    }

    /// <summary>Paints the overlay. Call after all layers and the tooltip, which the label leaves free.</summary>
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
        var color = box.ReachesOutOfWindow || box.ReachesOutOfParent ? Theme.ControlBoxHighlightCloseButton : Theme.Current.Accent;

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

        var fontSize = ui.Scale.ToFontPixels(TextSize.Small);
        var padding = ui.Scale.ToPixels(Theme.Spacing);
        var text = Label.Measure(fontSize, int.MaxValue);
        var textWidth = Math.Min(text.Width, ui.Scale.ToPixels(Theme.LargestHintWidth));
        var width = Math.Min(textWidth + padding * 2, window.Width);
        var place = GetLabelPlace(new Size(width, text.Height + padding * 2), box.Place, pointer, window);

        var theme = Theme.Current;

        painter.PopupFrame(place, theme.AppSoft, theme.FrameLine, Theme.FrameRadius);
        painter.Text(Rectangle.Inflate(place, -padding, -padding), Label, fontSize, theme.Contrast);
    }

    /// <summary>Places the label in the window, beside the box if there is space, else beside the pointer with its tooltip.</summary>
    private Rectangle GetLabelPlace(Size label, Rectangle box, Point pointer, Rectangle window)
    {
        var distance = ui.Scale.ToPixels(Theme.SmallSpacing);
        var arrowSize = ui.Scale.ToPixels(Theme.PointerSize);
        var tooltip = ui.Layers.Tooltip;

        var covered = new Rectangle(pointer, new Size(arrowSize, arrowSize));

        if (tooltip.IsShown)
        {
            covered = Rectangle.Union(covered, tooltip.Place);
        }

        var shownBox = Rectangle.Union(Rectangle.Intersect(box, window), covered);

        var place = FindPlaceBeside(Rectangle.Inflate(shownBox, distance, distance), label, pointer, window)
            ?? FindPlaceBeside(Rectangle.Inflate(covered, distance, distance), label, pointer, window);

        if (place != null)
        {
            return place.Value;
        }

        // The arrow covers a part of a wide label in a small window
        var left = Layout.GetPopupStart(pointer.X, pointer.X, label.Width, window.Width);
        var top = Layout.GetPopupStart(covered.Bottom, covered.Top - distance, label.Height, window.Height);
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
