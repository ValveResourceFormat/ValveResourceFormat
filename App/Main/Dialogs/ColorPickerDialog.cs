using System.Drawing;
using System.Threading.Tasks;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.App.Main;

/// <summary>Dialog that asks for a color, and shows each change at once in the content behind.</summary>
internal sealed class ColorPickerDialog : Dialog<Color?>
{
    /// <summary>Largest width of the body, in pixels at 100% scale.</summary>
    private const int BodyWidth = 340;

    /// <summary>Width for three digits, in pixels at 100% scale.</summary>
    private const int ByteWidth = 44;

    /// <summary>Number of digits that the user can type for a channel.</summary>
    private const int ByteLength = 3;

    /// <summary>Width for a number from 0 to 1 with four decimal places, in pixels at 100% scale.</summary>
    private const int NumberWidth = 64;

    private readonly Application App;
    private readonly AppWindow Window;
    private readonly Color OldColor;
    private readonly Action<Color> Changed;

    /// <summary>Current color, with the last hue while the color is a gray.</summary>
    private HsvColor NewHsv;

    private Color NewColor => NewHsv.ToColor();

    /// <summary>Last job of <see cref="PickFromScreenAsync"/>, or null.</summary>
    private Job? Picking;

    /// <param name="app">App that contains the window.</param>
    /// <param name="window">Window that shows the dialog.</param>
    /// <param name="color">Color to start with, whose alpha is ignored.</param>
    /// <param name="changed">Callback for each other color, and for the first one again after a cancel.</param>
    public ColorPickerDialog(Application app, AppWindow window, Color color, Action<Color> changed) : base("Color Picker")
    {
        App = app;
        Window = window;
        OldColor = Color.FromArgb(byte.MaxValue, color);
        Changed = changed;
        NewHsv = HsvColor.FromColor(OldColor, hueOfGray: 0);
    }

    /// <summary>Changes the color, and keeps the last hue for a gray.</summary>
    private void Choose(Color color) => Choose(HsvColor.FromColor(color, NewHsv.Hue));

    private void Choose(HsvColor color)
    {
        var lastColor = NewColor;
        NewHsv = color;

        if (NewColor != lastColor)
        {
            Changed(NewColor);
        }
    }

    public override void Build(Ui ui)
    {
        ui.NextMaxWidth(BodyWidth);

        using (ui.Form())
        {
            BuildColors(ui);

            using (ui.Row(hasSpacing: true))
            {
                var color = NewHsv;
                var isChanged = ui.ColorArea("Saturation and value", ref color);
                isChanged |= ui.HueStrip("Hue", ref color);

                if (isChanged)
                {
                    Choose(color);
                }
            }

            BuildChannels(ui);
            BuildNumber(ui, "H", HsvPart.Hue, decimals: 4);
            BuildNumber(ui, "S", HsvPart.Saturation, decimals: 2);
            BuildNumber(ui, "V", HsvPart.Value, decimals: 2);
        }
    }

    /// <summary>Builds the old and the new color side by side, and the eyedropper.</summary>
    private void BuildColors(Ui ui)
    {
        using (ui.Row(hasSpacing: true))
        {
            ui.Label("Old");

            using (ui.Row())
            {
                ui.ColorBox("Old color", OldColor);
                ui.ColorBox("New color", NewColor);
            }

            ui.Label("New");

            using (ui.Disable(!App.Platform.CanPickColor))
            {
                if (ui.IconButton("Pick color from screen", AppIcons.Icons["ColorEyeDropper"]))
                {
                    Jobs!.Restart(ref Picking, "Pick color from screen", PickFromScreenAsync);
                }
            }
        }
    }

    private void BuildChannels(Ui ui)
    {
        int red = NewColor.R;
        int green = NewColor.G;
        int blue = NewColor.B;
        var isChanged = false;

        using (ui.Row(hasSpacing: true))
        {
            using (ui.Row("R"))
            {
                ui.NextMaxWidth(ByteWidth);
                isChanged |= ui.NumberField("", ref red, 0, byte.MaxValue, followsTyping: true, maxLength: ByteLength);
            }

            using (ui.Row("G"))
            {
                ui.NextMaxWidth(ByteWidth);
                isChanged |= ui.NumberField("", ref green, 0, byte.MaxValue, followsTyping: true, maxLength: ByteLength);
            }

            using (ui.Row("B"))
            {
                ui.NextMaxWidth(ByteWidth);
                isChanged |= ui.NumberField("", ref blue, 0, byte.MaxValue, followsTyping: true, maxLength: ByteLength);
            }

            if (isChanged)
            {
                Choose(Color.FromArgb(red, green, blue));
            }

            ui.Label("#");
            var color = NewColor;

            if (ui.HexColorField("Hex", ref color))
            {
                Choose(color);
            }
        }
    }

    /// <summary>Builds the slider and the field for a part of the color.</summary>
    private void BuildNumber(Ui ui, string name, HsvPart part, int decimals)
    {
        using (ui.Item(name))
        using (ui.Row(name))
        {
            var color = NewHsv;
            var isChanged = ui.ColorSlider("", ref color, part);

            var number = color.Get(part);
            ui.NextMaxWidth(NumberWidth);

            if (ui.NumberField("", ref number, 0, 1, decimals, followsTyping: true))
            {
                color = color.With(part, number);
                isChanged = true;
            }

            if (isChanged)
            {
                Choose(color);
            }
        }
    }

    public override void BuildButtons(Ui ui)
    {
        if (ui.Button("Cancel"))
        {
            Cancel();
        }

        ui.NextIsMain();

        if (ui.Button("OK", isDefault: true))
        {
            Picking?.Cancel();
            Close(NewColor);
        }
    }

    public override void Cancel()
    {
        // Cancel first, because a color from the screen can still be in the queue
        Picking?.Cancel();
        Choose(OldColor);
        base.Cancel();
    }

    /// <summary>Follows the color under the pointer until the user picks one, or restores the last color.</summary>
    private async Task PickFromScreenAsync(Job job)
    {
        var lastColor = NewHsv;

        var picked = await job.Wait(App.Platform.PickColor(Window.PlatformWindow, color => App.UiQueue.Post(() =>
        {
            if (!job.IsCancelled)
            {
                Choose(color);
            }
        }), job.Token));

        if (picked is { } color)
        {
            Choose(color);
        }
        else
        {
            Choose(lastColor);
        }
    }
}
