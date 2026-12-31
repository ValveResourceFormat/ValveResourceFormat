#if DEBUG
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.App.Shell;

/// <summary>Number fields and sliders in the <see cref="Gallery"/>.</summary>
internal static class GalleryNumbers
{
    private static float CameraFov = 90;
    private static float ViewmodelFov = 64;
    private static int MaxTextureSize = 10240;
    private static int FontSize = 10;
    private static float MouseSensitivity = 4;
    private static float Volume = 0.5f;

    /// <summary>Number of all controls with a fixed look, above the limit of the last row.</summary>
    private static float Number = 80;

    public static void Build(Ui ui)
    {
        using (ui.Column(hasSpacing: true))
        {
            BuildSettings(ui);
            BuildNumberStates(ui);
        }
    }

    /// <summary>Number fields and sliders with the limits and steps of some settings.</summary>
    private static void BuildSettings(Ui ui)
    {
        using (ui.Form())
        {
            using (ui.Row("Camera FOV:"))
            {
                ui.NumberField("", ref CameraFov, 1, 170, decimals: 6);
            }

            using (ui.Row("Viewmodel FOV:"))
            {
                ui.NumberField("", ref ViewmodelFov, 50, 70, decimals: 6);
            }

            using (ui.Row("Max texture size:"))
            {
                ui.NumberField("", ref MaxTextureSize, 16, 10240, step: 64);
            }

            using (ui.Row("Text viewer font size:"))
            {
                ui.NumberField("", ref FontSize, 8, 24);
            }

            using (ui.Row("Mouse sensitivity:"))
            {
                // Leave space for the widest text, so that the bar keeps the size during a drag
                ui.NextMaxWidth(90);
                ui.Slider("", ref MouseSensitivity, 0, 8, step: 0.1);
                ui.Label($"{MouseSensitivity:0.0}");
            }

            using (ui.Row("Volume:"))
            {
                ui.NextMaxWidth(90);
                ui.Slider("", ref Volume, 0, 1, keyStep: 0.05);
                ui.Label($"{Volume:0%}");
            }
        }
    }

    private static void BuildNumberStates(Ui ui)
    {
        using (ui.Form())
        {
            using (ui.Row("Hovered:"))
            {
                ui.NextLooks(new ControlLook(ControlState.Hovered));
                ui.NumberField("Number", ref Number, 0, 100);
                ui.NextLooks(new ControlLook(ControlState.Hovered));
                ui.Slider("Slider", ref Number, 0, 100);
            }

            using (ui.Row("Focused:"))
            {
                ui.NextLooks(new ControlLook(ControlState.Normal, HasFocusRing: true));
                ui.NumberField("Number", ref Number, 0, 100);
                ui.NextLooks(new ControlLook(ControlState.Normal, HasFocusRing: true));
                ui.Slider("Slider", ref Number, 0, 100);
            }

            using (ui.Row("Disabled:"))
            using (ui.Disable(true))
            {
                ui.NumberField("Number", ref Number, 0, 100);
                ui.Slider("Slider", ref Number, 0, 100);
            }

            using (ui.Row("Beyond the limit:"))
            {
                ui.NumberField("Number", ref Number, 0, 50);
                ui.Slider("Slider", ref Number, 0, 50);
            }
        }
    }
}
#endif
