using System.Drawing;
using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Rows of settings in a <see cref="SectionPageControl.PageSection"/>. The name is at the left, and the control at the right end.</summary>
public static class SettingRowControl
{
    /// <summary>Largest width of a field, switcher or button, in pixels at 100% scale.</summary>
    private const int ControlWidth = 264;

    /// <summary>Smallest width of a field, in pixels at 100% scale.</summary>
    private const int SmallestFieldWidth = 124;

    /// <summary>Smallest height of a row, in pixels at 100% scale.</summary>
    private const int RowHeight = 38;

    /// <summary>Space above and below the content of a row, in pixels at 100% scale.</summary>
    private const int RowPadding = 6;

    private static readonly LayoutStyle RowStyle = new()
    {
        Arrangement = Arrangement.Row,
        Width = Sizing.Grow,
        Height = new Sizing(Grows: false, Smallest: RowHeight),
        Padding = new Edges(Theme.LargeSpacing, RowPadding, Theme.LargeSpacing, RowPadding),
        Gap = Theme.Spacing,
        AlignY = Alignment.Center,
    };

    /// <summary>Row that is a check box as a whole.</summary>
    private sealed class ToggleRow : CheckboxControl.State
    {
        public override void Draw(Painter painter)
        {
            if (Look.IsHoveredOrPressed)
            {
                painter.Box(Place, Theme.Current.HoveredRow);
            }
        }
    }

    /// <summary>Round switch with a knob, in place of the box of a check box.</summary>
    private sealed class Toggle : Control
    {
        public static readonly LayoutStyle Style = new() { Width = Sizing.Fixed(32), Height = Sizing.Fixed(Size) };

        /// <summary>Height in pixels at 100% scale, which is also the radius of round ends.</summary>
        private const int Size = 18;

        /// <summary>Space between the edge and the knob, in pixels at 100% scale.</summary>
        private const int KnobSpacing = Theme.SmallSpacing;

        /// <summary>Way of the knob, from 0 at the left to 1 at the right.</summary>
        private Fade Motion;

        /// <summary>Whether <see cref="Motion"/> has a value of an earlier frame.</summary>
        private bool HasShown;

        private ToggleRow Row => (ToggleRow)Parent!;

        public override void Animate(Ui ui)
        {
            Motion.Update(ui, Row.IsChecked, isAtOnce: !HasShown);
            HasShown = true;
        }

        public override void Draw(Painter painter)
        {
            var theme = Theme.Current;
            var look = Row.Look;
            var (fill, line, knob) = GetColors(theme, look, isOn: false);
            var (fillOn, lineOn, knobOn) = GetColors(theme, look, isOn: true);

            painter.Box(Place, Theme.Mix(fill, fillOn, Motion.Strength), Size);
            painter.Border(Place, Theme.Mix(line, lineOn, Motion.Strength), radius: Size);

            var spacing = Scale.ToPixels(KnobSpacing);
            var knobSize = Place.Height - 2 * spacing;
            var way = Place.Width - 2 * spacing - knobSize;
            var left = Place.X + spacing + (int)MathF.Round(way * Motion.Strength);
            var knobPlace = Place with { X = left, Width = knobSize };
            painter.Box(knobPlace.CenterY(knobSize), Theme.Mix(knob, knobOn, Motion.Strength), Size);

            if (look.HasFocusRing)
            {
                painter.FocusFrame(Place, Size);
            }
        }

        private static (Color Fill, Color Line, Color Knob) GetColors(Theme theme, ControlLook look, bool isOn)
        {
            if (look.State == ControlState.Disabled)
            {
                return (theme.DisabledButton, theme.DisabledFrameLine, theme.DisabledButtonText);
            }

            if (isOn)
            {
                var fill = look.IsHoveredOrPressed ? theme.HoveredChecked : theme.Accent;
                return (fill, fill, Theme.CheckMark);
            }

            var line = look.IsHoveredOrPressed ? theme.HoveredFrameLine : theme.FrameLine;
            return (theme.AppSoft, line, theme.ContrastSoft);
        }
    }

    /// <summary>Arranges the control of a setting at the right end of a row.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="name">Name of the setting.</param>
    /// <param name="kind">Kind of the control.</param>
    public static Scope SettingRow(this Ui ui, string name, SettingKind kind = SettingKind.Field, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        using (OpenName(ui, name, kind, file, line))
        {
            ui.Label(name, wraps: true, file: file, line: line);
        }

        return OpenControl(ui, kind, file, line);
    }

    /// <summary>Arranges a text and the field of a setting at the right end of a row.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="name">Name of the setting.</param>
    /// <param name="value">Text that can change in each frame, such as the number of a slider.</param>
    public static Scope SettingRow(this Ui ui, string name, ref DefaultInterpolatedStringHandler value, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        using (OpenName(ui, name, SettingKind.Field, file, line))
        {
            ui.Label(name, wraps: true, file: file, line: line);

            using (ui.OpenContainer(new LayoutStyle { MovesToEndX = true }, file, line))
            {
                // Wraps, because other labels are cut before the name wraps.
                // Without file and line, which identify the label of the name.
                ui.Label(ref value, wraps: true);
            }
        }

        return OpenControl(ui, SettingKind.Field, file, line);
    }

    /// <summary>Shows a check box as a toggle at the right end of a row. A click anywhere in the row counts.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="name">Name of the setting, which is also the name for automation.</param>
    /// <param name="isChecked">Whether the toggle is on, replaced after each change by the user.</param>
    /// <returns>Whether the user changed the toggle.</returns>
    public static bool SettingCheckbox(this Ui ui, string name, ref bool isChecked, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var row = ui.Add<ToggleRow>(Role.Checkbox, name, file, line, RowStyle);
        var isChanged = row.Update(ref isChecked);

        using (ui.Enter(row, file, line))
        {
            ItemText.Add(ui, name, TextSize.Normal, new LayoutStyle { Width = Sizing.Grow }).Wraps = true;
            ui.Add<Toggle>(Role.Icon, string.Empty, file, line, Toggle.Style);
        }

        return isChanged;
    }

    /// <inheritdoc cref="SettingCheckbox(Ui, string, ref bool, string, int)"/>
    public static void SettingCheckbox(this Ui ui, string name, IValue<bool> isChecked, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var value = isChecked.Value;

        if (ui.SettingCheckbox(name, ref value, file, line))
        {
            isChecked.Set(value);
        }
    }

    /// <summary>Arranges other content between the rows from top to bottom, such as a row of buttons.</summary>
    public static Scope SettingBlock(this Ui ui, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        return ui.OpenContainer(new LayoutStyle
        {
            Arrangement = Arrangement.Column,
            Width = Sizing.Grow,
            Padding = new Edges(Theme.LargeSpacing, Theme.Spacing, Theme.LargeSpacing, Theme.Spacing),
        }, file, line);
    }

    /// <summary>Opens a row and the part for the name.</summary>
    private static Scope OpenName(Ui ui, string name, SettingKind kind, string file, int line)
    {
        var style = RowStyle;

        if (kind == SettingKind.Buttons)
        {
            style = style with { Arrangement = Arrangement.WrappingRow };
        }

        ui.OpenContainer(style, file, line);
        ui.RowName = name;

        return ui.OpenContainer(new LayoutStyle { Arrangement = Arrangement.Row, Width = Sizing.Grow, Gap = Theme.Spacing, AlignY = Alignment.Center }, file, line);
    }

    /// <summary>Opens the part for the control, which also closes the row.</summary>
    private static Scope OpenControl(Ui ui, SettingKind kind, string file, int line)
    {
        var width = kind switch
        {
            SettingKind.Field => new Sizing(Grows: true, Smallest: SmallestFieldWidth, Largest: ControlWidth),
            SettingKind.Buttons => new Sizing(Grows: true, Largest: ControlWidth),
            _ => new Sizing(Grows: false, FitsContent: true),
        };

        var control = ui.OpenContainer(new LayoutStyle { Arrangement = Arrangement.Column, Width = width }, file, line);
        ui.FillsWidth = true;
        return control.WithOuter(1);
    }
}
