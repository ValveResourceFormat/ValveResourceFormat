#if DEBUG
using System.Drawing;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.App.Shell;

/// <summary>Buttons with a color or an icon, and controls to pick a color, in the <see cref="Gallery"/>.</summary>
internal static class GalleryColors
{
    private static HsvColor Hsv = new(0.6f, 0.75f, 0.8f);

    /// <summary>Color of the buttons and the field, which the other controls also change.</summary>
    private static Color Color = Hsv.ToColor();

    public static void Build(Ui ui)
    {
        using (ui.Column(hasSpacing: true))
        {
            BuildButtonStates(ui);

            ui.HexColorField("Hex", ref Color);

            using (ui.Row(hasSpacing: true))
            {
                BuildPickers(ui);
            }
        }
    }

    private static void BuildButtonStates(Ui ui)
    {
        using (ui.Row(hasSpacing: true))
        {
            ui.ColorButton("Color", Color);
            ui.NextLooks(new ControlLook(ControlState.Hovered));
            ui.ColorButton("Hovered color", Color);
            ui.NextLooks(new ControlLook(ControlState.Pressed));
            ui.ColorButton("Pressed color", Color);
            ui.NextLooks(new ControlLook(ControlState.Normal, HasFocusRing: true));
            ui.ColorButton("Focused color", Color);

            using (ui.Disable(true))
            {
                ui.ColorButton("Disabled color", Color);
            }
        }

        using (ui.Row(wraps: true, hasSpacing: true))
        {
            var icon = AppIcons.Icons["ColorEyeDropper"];

            ui.IconButton("Icon", icon);
            ui.NextLooks(new ControlLook(ControlState.Hovered));
            ui.IconButton("Hovered icon", icon);
            ui.NextLooks(new ControlLook(ControlState.Pressed));
            ui.IconButton("Pressed icon", icon);
            ui.NextLooks(new ControlLook(ControlState.Normal, HasFocusRing: true));
            ui.IconButton("Focused icon", icon);

            using (ui.Disable(true))
            {
                ui.IconButton("Disabled icon", icon);
            }

            ui.ColorBox("Color box", Color);
        }
    }

    private static void BuildPickers(Ui ui)
    {
        var isChanged = ui.ColorArea("Area", ref Hsv);
        ui.NextLooks(new ControlLook(ControlState.Normal, HasFocusRing: true));
        isChanged |= ui.HueStrip("Focused strip", ref Hsv);

        using (ui.Column())
        {
            isChanged |= ui.ColorSlider("Hue slider", ref Hsv, HsvPart.Hue);
            ui.NextLooks(new ControlLook(ControlState.Normal, HasFocusRing: true));
            isChanged |= ui.ColorSlider("Focused saturation slider", ref Hsv, HsvPart.Saturation);
            isChanged |= ui.ColorSlider("Value slider", ref Hsv, HsvPart.Value);
        }

        if (isChanged)
        {
            Color = Hsv.ToColor();
        }
    }
}
#endif
