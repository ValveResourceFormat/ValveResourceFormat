using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Round button for an active filter, which a press removes.</summary>
public static class ChipControl
{
    /// <summary>Largest width, at which a longer text is cut, in pixels at 100% scale.</summary>
    private const int LargestWidth = 220;

    /// <summary>Width and height of the icon in pixels at 100% scale.</summary>
    private const int IconSize = 18;

    private sealed class State : PressableControl
    {
        public static readonly LayoutStyle Style = new()
        {
            Arrangement = Arrangement.Row,
            Width = new Sizing(Grows: false, Largest: LargestWidth),
            Padding = new Edges(Theme.Spacing, Theme.ThinSpacing, Theme.Spacing, Theme.ThinSpacing),
            Gap = Theme.SmallSpacing,
            AlignY = Alignment.Center,
        };

        protected override ReadOnlySpan<char> HiddenText => IsCut ? Name : "Remove filter";

        public override PointerShape PointerShape => PointerShape.Hand;

        public override void Draw(Painter painter)
        {
            var theme = Theme.Current;

            var fill = Look.State switch
            {
                ControlState.Hovered => theme.HoverAccent,
                ControlState.Pressed => theme.Accent,
                _ => theme.Border,
            };

            painter.Box(Place, fill, Theme.LargeRadius * 2);

            if (Look.HasFocusRing)
            {
                painter.FocusFrame(Place, Theme.LargeRadius * 2);
            }
        }
    }

    /// <summary>Cross behind the text, which shows that a press removes the filter.</summary>
    private sealed class Cross : Control
    {
        public static readonly LayoutStyle Style = new() { Width = Sizing.Fixed(Theme.ArrowSize), Height = Sizing.Fixed(Theme.ArrowSize) };

        public override void Draw(Painter painter) => painter.Cross(Place, painter.LineWidth, Theme.Current.Contrast);
    }

    /// <summary>Shows an active filter.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="text">Text, which is also the name for automation.</param>
    /// <param name="icon">Icon in front of the text, or null for none.</param>
    /// <returns>Whether the user removes the filter.</returns>
    public static bool Chip(this Ui ui, string text, Icon? icon = null, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var chip = ui.Add<State>(Role.Button, text, file, line, State.Style);

        using (ui.Enter(chip, file, line))
        {
            if (icon != null)
            {
                ItemIcon.Add(ui, icon, IconSize);
            }

            ItemText.Add(ui, text, TextSize.Small).IsCutLast = true;
            ui.Add<Cross>(Role.Icon, string.Empty, file, line, Cross.Style);
        }

        return chip.IsClicked;
    }
}
