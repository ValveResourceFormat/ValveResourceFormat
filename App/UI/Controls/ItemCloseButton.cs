using System.Drawing;
using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Round close button inside of another control, such as a tab. Leaves the right and middle button to that control.</summary>
internal sealed class ItemCloseButton : PressableControl
{
    /// <summary>Width and height of the circle behind the mark, in pixels at 100% scale.</summary>
    private const int CircleSize = 18;

    /// <summary>Space between the circle and the mark, in pixels at 100% scale.</summary>
    private const int CirclePadding = 5;

    /// <summary>Whether the mark stands out less. Set by the control around the button, which is drawn first.</summary>
    public bool IsSoft { get; set; }

    /// <summary>Color of the circle under the pointer. Set by the control around the button, which is drawn first.</summary>
    public Color CircleColor { get; set; }

    protected override string HiddenText => Name;

    public override bool TakesFocus => false;

    public override bool IsPartOfParent => true;

    public override PointerShape PointerShape => PointerShape.Arrow;

    /// <summary>Adds a close button to the current control, in the middle of a place with the size of an icon.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="style">Layout options of the place, without a size.</param>
    public static ItemCloseButton Add(Ui ui, in LayoutStyle style = default, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var place = style with
        {
            Width = Sizing.Fixed(Theme.IconSize),
            Height = Sizing.Fixed(Theme.IconSize),
            AlignX = Alignment.Center,
            AlignY = Alignment.Center,
        };

        using (ui.OpenContainer(place, file, line))
        {
            return ui.Add<ItemCloseButton>(Role.Button, "Close", file, line, new LayoutStyle
            {
                Width = Sizing.Fixed(CircleSize),
                Height = Sizing.Fixed(CircleSize),
                Padding = new Edges(CirclePadding),
            });
        }
    }

    public override void Draw(Painter painter)
    {
        if (Look.IsHoveredOrPressed)
        {
            painter.Box(Place, CircleColor, CircleSize / 2);
        }

        var color = IsSoft ? Theme.Current.ContrastSoft : Theme.Current.Contrast;
        painter.Cross(ContentPlace, painter.LineWidth, color);
    }
}
