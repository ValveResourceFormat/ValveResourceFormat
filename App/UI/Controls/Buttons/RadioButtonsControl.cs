using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Several choices, of which one is on.</summary>
public static class RadioButtonsControl
{
    /// <summary>All choices together, which have the focus as one control.</summary>
    private sealed class Group : ChoiceGroup<RadioButton>
    {
        public override string? Value => Parts[SelectedIndex].Name;

        /// <summary>Gets the choice before or after the one that is on, and stops at both ends.</summary>
        protected override int? GetTarget(Key key) => key switch
        {
            Key.Up or Key.Left => Math.Max(SelectedIndex - 1, 0),
            Key.Down or Key.Right => Math.Min(SelectedIndex + 1, Parts.Count - 1),
            _ => null,
        };
    }

    private sealed class RadioButton : PressableControl
    {
        public Group Group => (Group)Container!;

        /// <summary>Icon in place of the circle and the text, or null.</summary>
        public Icon? Icon { get; set; }

        /// <summary>Width and height of <see cref="Icon"/> in the layout, in pixels.</summary>
        public int IconSize { get; set; }

        public override string? Value => IsSelected ? "true" : "false";

        protected override ReadOnlySpan<char> HiddenText => Icon != null ? Name : base.HiddenText;

        public override Measurement Measure(int width) => new(IconSize, IconSize, smallestWidth: IconSize);

        public override bool TakesFocus => false;

        /// <summary>Gives the focus to the group after a click.</summary>
        public override void OnClick(Ui ui, in InputEvent input)
        {
            base.OnClick(ui, input);
            Page!.LastFocused = Group;
            Page.FocusLast();
        }

        public override bool OnAction(Ui ui, ControlAction action, string? value) => action == ControlAction.Select && Press(ui, isByKey: false);

        /// <summary>Look with the focus ring of the group on the choice that is on.</summary>
        public ControlLook GetGroupLook() => Look with { HasFocusRing = IsSelected && Group.Look.HasFocusRing };

        public override void Draw(Painter painter)
        {
            if (Icon != null)
            {
                painter.FlatButtonFrame(Place, GetGroupLook(), isOn: IsSelected);
                painter.ButtonIcon(ContentPlace, Icon, isDisabled: Look.State == ControlState.Disabled);
            }
        }
    }

    /// <summary>Circle before the text. The one that is on shows the focus of the group.</summary>
    private sealed class Circle : Control
    {
        public override void Draw(Painter painter)
        {
            var button = (RadioButton)Parent!;
            ItemBox.Draw(painter, Place, button.GetGroupLook(), button.IsSelected, isRound: true);
        }
    }

    /// <summary>
    /// Shows a circle with a text for each choice. A text is cut with "..." when the space is too small.
    /// All of them are one stop of the Tab key, and the arrow keys choose at once.
    /// </summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="name">Name for automation.</param>
    /// <param name="selected">Index of the choice that is on, replaced after each other choice of the user.</param>
    /// <param name="texts">Text of each choice, at least one and all different.</param>
    /// <returns>Whether the user chose another one.</returns>
    public static bool RadioButtons(this Ui ui, string name, ref int selected, IReadOnlyList<string> texts, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var style = new LayoutStyle { Arrangement = Arrangement.Column, Width = ui.WidthOfButton, Gap = Theme.Spacing };
        return Add(ui, name, ref selected, texts, icons: null, style, file, line);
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
        return Add(ui, name, ref selected, texts, icons, style, file, line);
    }

    private static bool Add(Ui ui, string name, ref int selected, IReadOnlyList<string> texts, IReadOnlyList<Icon>? icons, in LayoutStyle style, string file, int line)
    {
        var group = ui.Add<Group>(Role.RadioGroup, name, file, line, style);
        var chosen = group.KeyTarget ?? selected;

        group.Parts.Clear();

        using (ui.Enter(group, file, line))
        {
            for (var i = 0; i < texts.Count; i++)
            {
                var button = icons == null
                    ? AddButton(ui, texts[i], style.Width, file, line)
                    : AddIconButton(ui, texts[i], icons[i], file, line);

                button.IsSelected = i == selected;
                button.Position = i + 1;
                button.Total = texts.Count;
                button.FixedLook = group.FixedLook;
                group.Parts.Add(button);

                if (button.IsClicked)
                {
                    chosen = i;
                }
            }
        }

        var isChanged = chosen != selected;
        selected = chosen;
        return isChanged;
    }

    private static RadioButton AddIconButton(Ui ui, string text, Icon icon, string file, int line)
    {
        using (ui.Item(text, file, line))
        {
            var button = ui.Add<RadioButton>(Role.RadioButton, text, file, line, new LayoutStyle { Padding = Theme.FlatPadding });
            button.Icon = icon;
            button.IconSize = ui.FieldSize.Height;
            return button;
        }
    }

    private static RadioButton AddButton(Ui ui, string text, Sizing width, string file, int line)
    {
        using (ui.Item(text, file, line))
        {
            var button = ui.Add<RadioButton>(Role.RadioButton, text, file, line, new LayoutStyle
            {
                Arrangement = Arrangement.Row,
                Width = width,
                Padding = Theme.FramePadding with { Left = 0, Right = 0 },
                Gap = Theme.Spacing,
                AlignY = Alignment.Center,
            });

            using (ui.Enter(button, file, line))
            {
                ui.Add<Circle>(Role.Icon, string.Empty, file, line, ItemBox.Style);
                ItemText.Add(ui, text, TextSize.Normal);
            }

            return button;
        }
    }
}
