#if DEBUG
using System.Drawing;
using System.Globalization;
using System.Text;

namespace ValveResourceFormat.UI.Core;

/// <summary>Description of a control or container in the last layout, for the <see cref="LayoutInspector"/> and automation. All sizes are in pixels.</summary>
public readonly record struct LayoutBox
{
    private readonly Role? Role;
    private readonly string OwnName;
    private readonly string? RowName;

    /// <summary>Kind of the control as in automation, or the arrangement of a container, such as "row".</summary>
    public string Kind { get; }

    /// <summary>Name of the control as in <see cref="ControlEntry.Name"/>, or an empty text for a container.</summary>
    public string Name
    {
        get
        {
            var name = ControlEntry.GetName(Role, OwnName, RowName);

            // GetName is empty for the label that shows the name of the row
            return name.Length > 0 ? name : OwnName;
        }
    }

    /// <summary>Place in the window, also where the box is clipped.</summary>
    public Rectangle Place { get; }

    /// <summary>Scale of the window, 1 for 100%.</summary>
    public float Scale { get; }

    /// <summary>Size that the box never shrinks below.</summary>
    public Size SmallestSize { get; }

    /// <summary>Size up to which the box grows, <see cref="int.MaxValue"/> without a limit.</summary>
    public Size LargestSize { get; }

    public int PaddingLeft { get; }

    public int PaddingTop { get; }

    public int PaddingRight { get; }

    public int PaddingBottom { get; }

    /// <summary>Space between two children.</summary>
    public int Gap { get; }

    public bool ReachesOutOfWindow { get; }

    /// <summary>Whether a part is outside of the box around or over its padding.</summary>
    public bool ReachesOutOfParent { get; }

    /// <summary>Whether a box around cuts off a part that is inside of the window.</summary>
    public bool IsClipped { get; }

    /// <summary>Call that built the box, or null for the window.</summary>
    public SourceLine? Source { get; }

    /// <param name="kind">Value of <see cref="Kind"/>.</param>
    /// <param name="element">Element with its final size and place.</param>
    /// <param name="parent">Place of the box around the element, without the padding.</param>
    /// <param name="window">Place of the whole window.</param>
    /// <param name="scale">Scale of the window.</param>
    internal LayoutBox(string kind, in LayoutElement element, Rectangle parent, Rectangle window, Scale scale)
    {
        var control = element.Control;
        var shown = Rectangle.Intersect(element.Place, window);

        Kind = kind;
        Role = control?.Role;
        OwnName = control?.Name ?? string.Empty;
        RowName = control?.RowName;
        Place = element.Place;
        Scale = scale.Factor;
        SmallestSize = new Size(element.Horizontal.SmallestSize, element.Vertical.SmallestSize);
        LargestSize = new Size(element.Horizontal.LargestSize, element.Vertical.LargestSize);
        PaddingLeft = element.Horizontal.PaddingStart;
        PaddingTop = element.Vertical.PaddingStart;
        PaddingRight = element.Horizontal.Padding - PaddingLeft;
        PaddingBottom = element.Vertical.Padding - PaddingTop;
        Gap = element.Gap;
        ReachesOutOfWindow = !window.Contains(Place);
        ReachesOutOfParent = !parent.Contains(Place);
        IsClipped = shown.HasArea() && !element.Clip.Contains(shown);
        Source = control?.Source ?? element.Source;
    }

    /// <summary>Converts pixels to a size at 100% scale, rounded to one decimal.</summary>
    public float ToUnscaled(int pixels) => MathF.Round(pixels / Scale, 1);

    /// <summary>Formats the description with one line for each value.</summary>
    public override string ToString()
    {
        var culture = CultureInfo.InvariantCulture;
        var text = new StringBuilder(Kind);

        if (Name.Length > 0)
        {
            text.Append(culture, $" \"{Name}\"");
        }

        text.Append(culture, $"\nPlace: {Place.X}, {Place.Y}");
        text.Append(culture, $"\nSize: {Place.Width} x {Place.Height}");

        if (Scale != 1)
        {
            text.Append(culture, $"\nAt 100%: {ToUnscaled(Place.X)}, {ToUnscaled(Place.Y)}, {ToUnscaled(Place.Width)} x {ToUnscaled(Place.Height)}");
        }

        text.Append(culture, $"\nSmallest: {SmallestSize.Width} x {SmallestSize.Height}");
        text.Append(culture, $"\nLargest: {FormatLimit(LargestSize.Width)} x {FormatLimit(LargestSize.Height)}");
        text.Append(culture, $"\nPadding: left {PaddingLeft}, top {PaddingTop}, right {PaddingRight}, bottom {PaddingBottom}");
        text.Append(culture, $"\nGap: {Gap}");

        if (ReachesOutOfWindow)
        {
            text.Append("\nReaches out of the window");
        }

        if (ReachesOutOfParent)
        {
            text.Append("\nReaches out of the box around it");
        }

        if (IsClipped)
        {
            text.Append("\nClipped");
        }

        if (Source != null)
        {
            text.Append(culture, $"\n{Source}");
        }

        return text.ToString();
    }

    private static string FormatLimit(int size) => size == int.MaxValue ? "any" : size.ToString(CultureInfo.InvariantCulture);
}
#endif
