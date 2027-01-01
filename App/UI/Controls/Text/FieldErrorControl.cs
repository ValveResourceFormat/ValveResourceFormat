using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Error of a text field above, over the content below the field.</summary>
public static class FieldErrorControl
{
    private sealed class State : Control
    {
        public static readonly LayoutStyle Style = new() { Width = Sizing.Grow, Padding = new Edges(Theme.Spacing) };

        public override void Draw(Painter painter)
        {
            var theme = Theme.Current;
            painter.PopupFrame(Place, theme.AppSoft, theme.Attention, Theme.FrameRadius);
        }
    }

    /// <summary>Shows the reason why a text can't be used. Takes no input, and moves nothing as the last part of a <see cref="Ui.Stack"/>.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="text">Text, which wraps.</param>
    public static void FieldError(this Ui ui, string text, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        // Space beside the box, as wide as beside the field
        using (ui.OpenContainer(new LayoutStyle { Width = Sizing.Grow, Padding = new Edges(Theme.Spacing, 0, Theme.Spacing, 0) }, file, line))
        using (ui.Enter(ui.Add<State>(Role.Group, string.Empty, file, line, State.Style), file, line))
        {
            ui.Label(text, wraps: true, file: file, line: line);
        }
    }
}
