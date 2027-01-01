using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Frame of a <see cref="Popover"/>, which scrolls in a window that is too low.</summary>
internal static class PopoverControl
{
    private sealed class Frame : ScrollArea
    {
        public static readonly LayoutStyle Style = new() { ScrollsY = true };

        public override bool OnInput(Ui ui, in InputEvent input)
        {
            if (input is { Kind: InputKind.KeyPressed, Key: Key.Escape, Modifiers: KeyModifiers.None, IsRepeat: false })
            {
                Dialog!.Cancel();
                return true;
            }

            return base.OnInput(ui, input);
        }

        public override void Draw(Painter painter)
        {
            var theme = Theme.Current;

            painter.PopupFrame(Place, theme.AppMiddle, theme.Border, Theme.LargeRadius);
            base.Draw(painter);
        }
    }

    /// <summary>Builds the frame with the controls.</summary>
    public static void Build(Ui ui, Popover popover, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var frame = ui.Add<Frame>(Role.Dialog, popover.Title, file, line, Frame.Style);
        frame.Update(ui);
        popover.Frame = frame;

        // The padding scrolls with the content, up to the edges of the frame
        using (ui.Enter(frame))
        using (ui.OpenContainer(new LayoutStyle { Width = Sizing.Grow, Padding = new Edges(Theme.Spacing), Gap = Theme.Spacing }))
        using (ui.Page(popover.Page))
        {
            ui.RunPage(popover.Page);
        }
    }
}
