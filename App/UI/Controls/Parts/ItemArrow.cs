using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Arrow inside of another control, such as a dropdown.</summary>
internal sealed class ItemArrow : Control
{
    private static readonly LayoutStyle Style = new() { Width = Sizing.Fixed(Theme.ArrowSize), Height = Sizing.Fixed(Theme.ArrowSize) };

    /// <summary>Whether the arrow points down, or else to the right.</summary>
    private bool PointsDown;

    /// <summary>Adds an arrow to the current control.</summary>
    public static void Add(Ui ui, bool pointsDown, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
        => ui.Add<ItemArrow>(Role.Icon, string.Empty, file, line, Style).PointsDown = pointsDown;

    public override void Draw(Painter painter)
    {
        var color = IsEnabled ? Theme.Current.Contrast : Theme.Current.ContrastSoft;
        painter.Chevron(Place, PointsDown, color);
    }
}
