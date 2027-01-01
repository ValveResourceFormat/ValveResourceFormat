using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Flat button with an icon and a text, for a filter that is on or off.</summary>
public static class FilterButtonControl
{
    /// <summary>Smallest width, which lines up the buttons of several rows, in pixels at 100% scale.</summary>
    private const int SmallestWidth = 130;

    private sealed class State : PressableControl
    {
        public static readonly LayoutStyle Style = new()
        {
            Arrangement = Arrangement.Row,
            Width = new Sizing(Grows: true, SmallestWidth),
            Padding = new Edges(Theme.SmallSpacing, Theme.ThinSpacing, Theme.Spacing, Theme.ThinSpacing),
            Gap = Theme.SmallSpacing,
            AlignY = Alignment.Center,
        };

        public override PointerShape PointerShape => PointerShape.Hand;

        public override void Draw(Painter painter) => painter.FlatButtonFrame(Place, Look, isOn: IsSelected);
    }

    /// <summary>Shows a button for a filter, over the free width.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="text">Text, which is also the name for automation.</param>
    /// <param name="icon">Icon in front of the text.</param>
    /// <param name="isOn">Whether the filter is on, replaced after each change by the user.</param>
    /// <returns>Whether the user changed the filter.</returns>
    public static bool FilterButton(this Ui ui, string text, Icon icon, ref bool isOn, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var button = ui.Add<State>(Role.Toggle, text, file, line, State.Style);
        var isChanged = button.Toggle(ref isOn);

        using (ui.Enter(button, file, line))
        {
            ItemIcon.Add(ui, icon, Theme.IconSize);
            ItemText.Add(ui, text, TextSize.Normal);
        }

        return isChanged;
    }
}
