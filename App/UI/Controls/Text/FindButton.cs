using System.Drawing;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Small button with a magnifying glass, in the corner above the vertical scrollbar of a text.</summary>
internal sealed class FindButton : PressableControl
{
    /// <summary>Space around the magnifying glass in pixels at 100% scale.</summary>
    private const int IconPadding = 4;

    public static readonly LayoutStyle Style = new()
    {
        Width = Sizing.Fixed(Theme.ScrollbarWidth),
        Height = Sizing.Fixed(Theme.ScrollbarWidth),
        Padding = new Edges(IconPadding),
    };

    protected override ReadOnlySpan<char> HiddenText => Name;

    /// <summary>Tab leaves the text, where a key does the same as the button.</summary>
    public override bool TakesFocus => false;

    public override PointerShape PointerShape => PointerShape.Hand;

    public override string? ShortcutText => "Ctrl+F";

    public override void Draw(Painter painter)
    {
        var theme = Theme.Current;

        if (Look.IsHoveredOrPressed)
        {
            painter.Box(Place, theme.HoveredRow, Theme.FrameRadius);
        }

        var color = Look.IsHoveredOrPressed ? theme.Contrast : theme.ContrastSoft;
        painter.Magnifier(ContentPlace, color);
    }
}
