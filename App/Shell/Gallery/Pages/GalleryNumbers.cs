#if DEBUG
using ValveResourceFormat.App.Main;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.Shell;

/// <summary>Number fields, sliders and vectors.</summary>
internal sealed class GalleryNumbers(Tab tab) : GalleryPage(tab, "Numbers and sliders")
{
    /// <summary>Largest width of a slider in front of a text, in pixels at 100% scale. A longer text must not resize the bar during a drag.</summary>
    private const int SliderWidth = 90;

    private const int FrameCount = 4;

    /// <summary>Largest width of a vector in pixels at 100% scale.</summary>
    private const int VectorWidth = 200;

    private float CameraFov = 90;
    private float ViewmodelFov = 64;
    private int MaxTextureSize = 10240;
    private int FontSize = 10;
    private float Unlimited = 1234.5f;
    private float MouseSensitivity = 4;
    private float Volume = 0.5f;
    private int Frame = 2;

    /// <summary>Number of all controls with a fixed state, above the limit of those beyond the range.</summary>
    private float Number = 80;

    private float WholeNumber = 1;
    private float NoNumber = float.NaN;
    private Vector4 Vector = new(0.5f, -12345.678f, 1, 0);

    protected override void Build(Ui ui)
    {
        BuildNumberFields(ui);
        BuildSliders(ui);
        BuildSlidersWithField(ui);
        BuildVectors(ui);
    }

    private void BuildNumberFields(Ui ui)
    {
        using (ui.Group("Number fields"))
        {
            ui.NextMaxWidth(FormWidth);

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

                using (ui.Row("Without limits:"))
                {
                    ui.NumberField("", ref Unlimited);
                }
            }

            using (ui.Row(wraps: true, hasSpacing: true))
            {
                foreach (var state in GalleryState.All)
                {
                    using (state.OpenNamed(ui))
                    {
                        ui.NumberField("", ref Number, 0, 100);
                    }
                }

                using (OpenNamed(ui, "Beyond the range"))
                {
                    ui.NumberField("", ref Number, 0, 50);
                }

                using (OpenNamed(ui, "Narrow", GalleryState.NarrowWidth))
                {
                    ui.NumberField("", ref Unlimited);
                }
            }
        }
    }

    private void BuildSliders(Ui ui)
    {
        using (ui.Group("Sliders"))
        {
            ui.NextMaxWidth(FormWidth);

            using (ui.Form())
            {
                using (ui.Row("Mouse sensitivity:"))
                {
                    ui.NextMaxWidth(SliderWidth);
                    ui.Slider("", ref MouseSensitivity, 0, 8, step: 0.1);
                    ui.Label($"{MouseSensitivity:0.0}");
                }

                using (ui.Row("Volume:"))
                {
                    ui.NextMaxWidth(SliderWidth);
                    ui.Slider("", ref Volume, 0, 1, keyStep: 0.05);
                    ui.Label($"{Volume:0%}");
                }

                using (ui.Row("Frame:"))
                {
                    ui.NextMaxWidth(SliderWidth);
                    ui.FrameSlider("", ref Frame, FrameCount);
                    ui.Label($"{Frame + 1} / {FrameCount}");
                }
            }

            using (ui.Row(wraps: true, hasSpacing: true))
            {
                foreach (var state in GalleryState.WithoutPointer)
                {
                    using (state.OpenNamed(ui))
                    {
                        ui.Slider("", ref Number, 0, 100);
                    }
                }

                using (OpenNamed(ui, "Beyond the range"))
                {
                    ui.Slider("", ref Number, 0, 50);
                }
            }
        }
    }

    private void BuildSlidersWithField(Ui ui)
    {
        using (ui.Group("Sliders with a field"))
        using (ui.Row(wraps: true, hasSpacing: true))
        {
            foreach (var state in GalleryState.WithoutPointer)
            {
                using (state.OpenNamed(ui))
                {
                    ui.SliderWithField("", ref Number, 0, 100);
                }
            }

            using (OpenNamed(ui, "Whole numbers"))
            {
                ui.SliderWithField("", ref WholeNumber, 0, 3, isWhole: true);
            }

            using (OpenNamed(ui, "Without a number"))
            {
                ui.SliderWithField("", ref NoNumber, 0, 1);
            }

            using (OpenNamed(ui, "Beyond the range"))
            {
                ui.SliderWithField("", ref Number, 0, 50);
            }
        }
    }

    private void BuildVectors(Ui ui)
    {
        using (ui.Group("Vectors"))
        using (ui.Row(wraps: true, hasSpacing: true))
        {
            using (OpenNamed(ui, "Two numbers", VectorWidth))
            {
                ui.VectorField(ref Vector, count: 2);
            }

            using (OpenNamed(ui, "Three numbers", VectorWidth))
            {
                ui.VectorField(ref Vector, count: 3, decimals: 2);
            }

            using (OpenNamed(ui, "Four numbers", VectorWidth))
            {
                ui.VectorField(ref Vector, count: 4);
            }

            using (OpenNamed(ui, "Disabled vector", VectorWidth))
            using (ui.Disable(true))
            {
                ui.VectorField(ref Vector, count: 4);
            }
        }
    }
}
#endif
