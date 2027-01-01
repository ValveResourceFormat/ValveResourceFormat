using System.Drawing;
using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;
using ValveResourceFormat.UI.Text;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Names of a path beside each other, as many as fit. The control around takes the input.</summary>
internal sealed class PathNames : Control
{
    /// <summary>With this padding, the first name begins at the place of the text in a field.</summary>
    private static readonly LayoutStyle Style = new()
    {
        Width = Sizing.Grow,
        Padding = Theme.FramePadding with { Left = Theme.SmallSpacing, Right = Theme.SmallSpacing },
    };

    /// <summary>Width in em that <see cref="Lead"/> leaves to the names.</summary>
    private const int SmallestNamesWidth = 5;

    /// <summary>Largest width in em that the names take from the controls beside. A longer last name is cut before those go.</summary>
    private const int LargestShortWidth = 12;

    /// <summary>Visible part of the path.</summary>
    /// <param name="Name">Index of the name that the part leads to, or null for the cross.</param>
    /// <param name="Text">Text of the part, or null for the cross.</param>
    /// <param name="Place">Place in pixels of the window.</param>
    public readonly record struct Part(int? Name, ShapedText? Text, Rectangle Place);

    /// <summary>Parts of the last layout from left to right.</summary>
    private readonly List<Part> Parts = [];

    /// <summary>Shaped names, from the top folder on.</summary>
    private readonly List<ShapedText> Names = [];

    private ShapedText Dots = null!;

    /// <summary>Text in front of the names, or null for none.</summary>
    private ShapedText? Lead;

    /// <summary>Place of <see cref="Lead"/> in pixels of the window, or null when it doesn't fit.</summary>
    private Rectangle? LeadPlace;

    /// <summary>Whether a cross stands behind the last name.</summary>
    private bool HasCross;

    /// <summary>Font size in pixels per em.</summary>
    private int FontSize;

    /// <summary>Index in <see cref="Parts"/> that the keys have chosen. <see cref="int.MaxValue"/> follows the last part in every width.</summary>
    private int Chosen = int.MaxValue;

    /// <summary>Part under the pointer, or null.</summary>
    public Part? Hovered { get; private set; }

    /// <summary>Index in <see cref="Parts"/> where the keys are.</summary>
    private int ChosenIndex => Math.Min(Chosen, Parts.Count - 1);

    /// <summary>Part where the keys are.</summary>
    public Part ChosenPart => Parts[ChosenIndex];

    /// <summary>Whether names are left out or cut.</summary>
    public bool IsShortened { get; private set; }

    private int PartPadding => Scale.ToPixels(Theme.SmallSpacing);

    /// <summary>Width and height of the chevron between two names, and of the cross, in pixels.</summary>
    private int MarkSize => Scale.ToPixels(Theme.ArrowSize);

    private int CrossWidth => HasCross ? MarkSize + 2 * PartPadding : 0;

    private int LeadWidth => Lead == null ? 0 : GetWidth(Lead);

    /// <summary>Adds the names to the current control.</summary>
    public static PathNames Add(Ui ui, IReadOnlyList<string> names, string? lead, bool hasCross, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var control = ui.Add<PathNames>(Role.Icon, string.Empty, file, line, Style);
        control.Names.Clear();

        // Not with foreach, which allocates for an interface
        for (var i = 0; i < names.Count; i++)
        {
            control.Names.Add(ui.Fonts.Shape(names[i]));
        }

        control.Dots = ui.Fonts.ShapeDots(control.Names[0].Font);
        control.Lead = lead == null ? null : ui.Fonts.Shape(lead);
        control.HasCross = hasCross;
        control.FontSize = ui.Scale.ToFontPixels(TextSize.Normal);
        return control;
    }

    /// <summary>Whether a part leads to another folder than the one of the path.</summary>
    public bool LeadsElsewhere(Part part) => part.Name != Names.Count - 1;

    /// <summary>Moves the keys to the last part, for another path.</summary>
    public void ResetKeys() => Chosen = int.MaxValue;

    /// <summary>Moves the keys along the parts.</summary>
    /// <returns>Whether the key has an effect.</returns>
    public bool PressKey(Key key)
    {
        int? target = key switch
        {
            Key.Left => Math.Max(ChosenIndex - 1, 0),
            Key.Right => ChosenIndex + 1,
            Key.Home => 0,
            Key.End => int.MaxValue,
            _ => null,
        };

        Chosen = target ?? Chosen;
        return target != null;
    }

    /// <summary>Finds the part at a position in pixels of the window. A chevron belongs to the next part.</summary>
    /// <returns>The part, or null for <see cref="Lead"/> and the space behind the last part.</returns>
    public Part? FindPart(Point position)
    {
        if (Parts.Count == 0 || position.X < Parts[0].Place.X)
        {
            return null;
        }

        foreach (var part in Parts)
        {
            if (position.X < part.Place.Right)
            {
                return part;
            }
        }

        return null;
    }

    private int GetWidth(ShapedText text) => text.Measure(FontSize, int.MaxValue).Width + 2 * PartPadding;

    /// <summary>Gets the width of the names from one on, with the cross. In front of any but the first one stands "...".</summary>
    /// <param name="firstShown">Index of the first name behind the "...".</param>
    /// <param name="showsTop">Whether the first name also shows in front of the "...".</param>
    private int GetWidth(int firstShown, bool showsTop)
    {
        var width = CrossWidth;

        if (showsTop)
        {
            width += GetWidth(Names[0]) + MarkSize;
        }

        if (firstShown > 0)
        {
            width += GetWidth(Dots) + MarkSize;
        }

        for (var i = firstShown; i < Names.Count; i++)
        {
            width += GetWidth(Names[i]);
        }

        return width + (Names.Count - firstShown - 1) * MarkSize;
    }

    /// <summary>Gets the width of the last name, with the "..." for all others.</summary>
    private int GetShortWidth() => GetWidth(Names.Count - 1, showsTop: false);

    public override Measurement Measure(int width)
    {
        var wholeWidth = LeadWidth + GetWidth(firstShown: 0, showsTop: false);
        var height = Dots.Font.GetLineHeight(FontSize);
        var shortWidth = Math.Min(GetShortWidth(), LargestShortWidth * FontSize);
        return new Measurement(wholeWidth, height, SmallestWidth: FontSize, UnbrokenWidth: LeadWidth + shortWidth);
    }

    public override void Animate(Ui ui)
    {
        Arrange();

        var isPointed = ((Control)Parent!).Look.State is ControlState.Hovered or ControlState.Pressed;
        Hovered = isPointed && ui.Pointer is { } position ? FindPart(position) : null;
    }

    /// <summary>Places as many names as fit. Leaves out those behind the first one, then the first one, and cuts the last one.</summary>
    private void Arrange()
    {
        var place = Rectangle.Inflate(ContentPlace, 0, Scale.ToPixels(Theme.ThinSpacing));
        var left = place.X;

        Parts.Clear();
        LeadPlace = null;

        var smallestWidth = Math.Min(GetShortWidth(), SmallestNamesWidth * FontSize);

        if (Lead != null && LeadWidth + smallestWidth <= place.Width)
        {
            LeadPlace = place with { Width = LeadWidth };
            left += LeadWidth;
        }

        var firstShown = FindFirstShown(place.Right - left, out var showsTop);

        if (showsTop)
        {
            AddPart(0, Names[0]);
            left += MarkSize;
        }

        if (firstShown > 0)
        {
            AddPart(firstShown - 1, Dots);
            left += MarkSize;
        }

        for (var i = firstShown; i < Names.Count - 1; i++)
        {
            AddPart(i, Names[i]);
            left += MarkSize;
        }

        var lastWidth = GetWidth(Names[^1]);
        var largestWidth = Math.Max(place.Right - CrossWidth - left, 0);
        IsShortened = firstShown > 0 || lastWidth > largestWidth;
        Parts.Add(new Part(Names.Count - 1, Names[^1], place with { X = left, Width = Math.Min(lastWidth, largestWidth) }));

        if (HasCross)
        {
            Parts.Add(new Part(Name: null, Text: null, place with { X = Parts[^1].Place.Right, Width = CrossWidth }));
        }

        void AddPart(int name, ShapedText text)
        {
            var width = GetWidth(text);
            Parts.Add(new Part(name, text, place with { X = left, Width = width }));
            left += width;
        }
    }

    /// <summary>Finds the first name that shows behind the "...", or 0 when all names fit.</summary>
    /// <param name="width">Space for the names in pixels.</param>
    /// <param name="showsTop">Whether the first name also shows in front of the "...".</param>
    private int FindFirstShown(int width, out bool showsTop)
    {
        showsTop = false;

        if (GetWidth(firstShown: 0, showsTop: false) <= width)
        {
            return 0;
        }

        for (var i = 2; i < Names.Count; i++)
        {
            if (GetWidth(i, showsTop: true) <= width)
            {
                showsTop = true;
                return i;
            }
        }

        return Names.Count - 1;
    }

    public override void Draw(Painter painter)
    {
        var theme = Theme.Current;

        // Without Animate, as in the picture of a closing group, there are no parts
        if (Parts.Count == 0)
        {
            return;
        }

        if (Lead != null)
        {
            var start = LeadPlace ?? Parts[0].Place;
            painter.Box(Rectangle.Union(start, Parts[^1].Place), theme.HoveredRow, Theme.FrameRadius);
        }

        if (LeadPlace is { } leadPlace)
        {
            painter.Text(GetTextPlace(leadPlace), Lead!, FontSize, theme.ContrastSoft);
        }

        for (var i = 0; i < Parts.Count; i++)
        {
            var part = Parts[i];

            if (i > 0 && part.Text != null)
            {
                painter.Chevron(GetMarkPlace(part.Place, part.Place.X - MarkSize), pointsDown: false, theme.ContrastSoft);
            }

            DrawPart(painter, part);

            if (i == ChosenIndex && ((Control)Parent!).Look.HasFocusRing)
            {
                painter.FocusFrame(part.Place, Theme.RowRadius);
            }
        }
    }

    private void DrawPart(Painter painter, Part part)
    {
        var theme = Theme.Current;

        if (part == Hovered && LeadsElsewhere(part))
        {
            painter.Box(part.Place, theme.SelectedRow, Theme.RowRadius);
        }

        if (part.Text == null)
        {
            painter.Cross(GetMarkPlace(part.Place, part.Place.X + PartPadding), painter.LineWidth, theme.Contrast);
        }
        else
        {
            painter.CutText(GetTextPlace(part.Place), part.Text, FontSize, theme.Contrast, TextCut.End);
        }
    }

    private Rectangle GetTextPlace(Rectangle place) => new(place.X + PartPadding, ContentPlace.Y, place.Width - 2 * PartPadding, ContentPlace.Height);

    private Rectangle GetMarkPlace(Rectangle place, int left) => new Rectangle(left, place.Y, MarkSize, place.Height).CenterY(MarkSize);
}
