using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Several choices, of which one is on.</summary>
public static class RadioButtonsControl
{
    /// <summary>Circle with a text behind.</summary>
    private sealed class CircleButton : RadioButton
    {
        public override void Build(Ui ui, string file, int line)
        {
            ui.Add<Circle>(Role.Icon, string.Empty, file, line, ItemBox.Style);
            ItemText.Add(ui, Name, TextSize.Normal);
        }
    }

    private sealed class Circle : Control
    {
        public override void Draw(Painter painter)
        {
            var button = (CircleButton)Parent!;
            ItemBox.Draw(painter, Place, button.GroupLook, button.IsSelected, isRound: true);
        }
    }

    /// <summary>Icon with the text as the tooltip.</summary>
    private sealed class IconButton : RadioButton
    {
        public Icon? Icon { get; set; }

        /// <summary>Width and height of <see cref="Icon"/> in the layout, in pixels.</summary>
        private int IconSize;

        protected override ReadOnlySpan<char> HiddenText => Name;

        public override void Build(Ui ui, string file, int line) => IconSize = ui.FieldSize.Height;

        public override Measurement Measure(int width) => new(IconSize, IconSize, smallestWidth: IconSize);

        public override void Draw(Painter painter)
        {
            painter.FlatButtonFrame(Place, GroupLook, isOn: IsSelected);
            painter.ButtonIcon(ContentPlace, Icon!, isDisabled: Look.State == ControlState.Disabled);
        }
    }

    /// <summary>
    /// Shows a circle with a text for each choice, below each other. A text is cut with "..." when the space is too small.
    /// All of them are one stop of the Tab key, and the arrow keys choose at once.
    /// </summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="name">Name for automation.</param>
    /// <param name="selected">Index of the choice that is on, replaced after each other choice of the user.</param>
    /// <param name="texts">Text of each choice, at least one and all different.</param>
    /// <returns>Whether the user chose another one.</returns>
    public static bool RadioButtons(this Ui ui, string name, ref int selected, IReadOnlyList<string> texts, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var width = ui.WidthOfButton;
        var style = new LayoutStyle { Arrangement = Arrangement.Column, Width = width, Gap = Theme.Spacing };

        var buttonStyle = new LayoutStyle
        {
            Arrangement = Arrangement.Row,
            Width = width,
            Padding = Theme.FramePadding with { Left = 0, Right = 0 },
            Gap = Theme.Spacing,
            AlignY = Alignment.Center,
        };

        var group = ui.Add<RadioGroup>(Role.RadioGroup, name, file, line, style);
        return group.AddButtons<CircleButton>(ui, ref selected, texts, buttonStyle, file, line);
    }

    /// <summary>Shows an icon for each choice, beside each other, with the text as the tooltip.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="name">Name for automation.</param>
    /// <param name="selected">Index of the choice that is on, replaced after each other choice of the user.</param>
    /// <param name="texts">Text of each choice, at least one and all different.</param>
    /// <param name="icons">Icon of each choice.</param>
    /// <returns>Whether the user chose another one.</returns>
    public static bool RadioButtons(this Ui ui, string name, ref int selected, IReadOnlyList<string> texts, IReadOnlyList<Icon> icons, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var style = new LayoutStyle { Arrangement = Arrangement.Row, Gap = Theme.ThinSpacing };
        var buttonStyle = new LayoutStyle { Padding = Theme.FlatPadding };

        var group = ui.Add<RadioGroup>(Role.RadioGroup, name, file, line, style);
        var isChanged = group.AddButtons<IconButton>(ui, ref selected, texts, buttonStyle, file, line);

        for (var i = 0; i < icons.Count; i++)
        {
            ((IconButton)group.Parts[i]).Icon = icons[i];
        }

        return isChanged;
    }
}
