#if DEBUG
using System.Drawing;
using System.Threading.Tasks;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.App.Shell;

/// <summary>Controls that show or pick a color.</summary>
internal sealed class GalleryColors(Tab tab) : GalleryPage(tab, "Colors")
{
    /// <summary>Largest width of the button that opens the color picker, in pixels at 100% scale.</summary>
    private const int ButtonWidth = 80;

    /// <summary>Smallest height of the color box, which has none of its own, in pixels at 100% scale.</summary>
    private const int BoxHeight = 30;

    /// <summary>States of the parts of a color, which look the same under the pointer and are never disabled.</summary>
    private static readonly GalleryState[] PartStates = [GalleryState.Normal, GalleryState.Focused];

    /// <summary>Color of all controls.</summary>
    private HsvColor Hsv = new(0.6f, 0.75f, 0.8f);

    private Color Color => Hsv.ToColor();

    protected override void Build(Ui ui)
    {
        using (ui.Group("Color picker"))
        {
            ui.NextMaxWidth(ButtonWidth);

            if (ui.ColorButton("Open color picker", Color))
            {
                Tab.Jobs.Start("Color picker", PickAsync);
            }
        }

        using (ui.Group("Buttons with a color"))
        using (ui.Row(wraps: true, hasSpacing: true))
        {
            foreach (var state in GalleryState.All)
            {
                using (state.OpenNamed(ui))
                {
                    ui.ColorButton("", Color);
                }
            }
        }

        using (ui.Group("Fields for a hex color"))
        using (ui.Row(wraps: true, hasSpacing: true))
        {
            foreach (var state in GalleryState.All)
            {
                using (state.OpenNamed(ui))
                {
                    BuildHexField(ui);
                }
            }
        }

        using (ui.Group("Box that shows a color"))
        {
            ui.NextMaxWidth(GalleryState.Width);

            using (ui.Area(BoxHeight))
            {
                ui.ColorBox("Color box", Color);
            }
        }

        using (ui.Group("Parts of a color"))
        using (ui.Row(wraps: true, hasSpacing: true))
        {
            foreach (var state in PartStates)
            {
                using (state.OpenNamed(ui))
                {
                    BuildParts(ui, state);
                }
            }
        }
    }

    private void BuildHexField(Ui ui)
    {
        var color = Color;

        if (ui.HexColorField("", ref color))
        {
            Choose(color);
        }
    }

    private void BuildParts(Ui ui, GalleryState state)
    {
        using (ui.Row(hasSpacing: true))
        {
            ui.ColorArea("Area", ref Hsv);
            state.ApplyTo(ui);
            ui.HueStrip("Strip", ref Hsv);
        }

        state.ApplyTo(ui);
        ui.ColorSlider("Hue slider", ref Hsv, HsvPart.Hue);
        state.ApplyTo(ui);
        ui.ColorSlider("Saturation slider", ref Hsv, HsvPart.Saturation);
        state.ApplyTo(ui);
        ui.ColorSlider("Value slider", ref Hsv, HsvPart.Value);
    }

    /// <summary>Changes the color, and keeps the last hue for a gray.</summary>
    private void Choose(Color color) => Hsv = HsvColor.FromColor(color, Hsv.Hue);

    private async Task PickAsync(Job job)
    {
        var window = Tab.App.Windows[0];
        await new ColorPickerDialog(Tab.App, window, Color, Choose).Ask(window.Content, job);
    }
}
#endif
