using System.Drawing;
using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Button with an icon in place of a text.</summary>
public static class IconButtonControl
{
    private sealed class State : PressableControl
    {
        public Icon? Icon { get; set; }

        /// <summary>Width and height of the icon in the layout, in pixels.</summary>
        public int IconSize { get; set; }

        /// <summary>Whether the frame shows only under the pointer.</summary>
        public bool IsFlat { get; set; }

        /// <summary>Whether a mouse press counts at once, and again and again until the release. Pauses while the pointer is beside the button.</summary>
        public bool Repeats { get; set; }

        /// <summary>Time of the next repeat. Outdated unless the button is held.</summary>
        private TimeSpan RepeatTime;

        /// <summary>Whether the button looks released, so that each repeat shows as a press.</summary>
        private bool IsBetweenPresses;

        public override TimeSpan? NextRepeat => Repeats ? RepeatTime : null;

        protected override ReadOnlySpan<char> HiddenText => Name;

        public override PointerShape PointerShape => PointerShape.Hand;

        public override bool TakesFocusAt(Point position) => false;

        public override Measurement Measure(int width) => new(IconSize, IconSize, smallestWidth: IconSize);

        public override bool OnInput(Ui ui, in InputEvent input)
        {
            switch (input.Kind)
            {
                case InputKind.ButtonPressed when Repeats:
                    // Half an interval more, in which the button looks released before the first repeat
                    RepeatTime = ui.Time + ui.InputSettings.RepeatDelay + ui.InputSettings.RepeatInterval / 2;
                    return Press(ui, isByKey: false);

                // Not after a new press in the same frame
                case InputKind.ButtonRepeated when NextRepeat <= ui.Time:
                    RepeatTime = ui.Time + ui.InputSettings.RepeatInterval;
                    var isPointed = ui.Pointer is { } position && IsAt(position);
                    return isPointed && Press(ui, isByKey: false);

                case InputKind.ButtonReleased when Repeats:
                    // The press has counted already
                    return true;

                default:
                    return base.OnInput(ui, input);
            }
        }

        /// <summary>Shows the repeats of a held button, and requests the frame for the next change of the look.</summary>
        public override void Animate(Ui ui)
        {
            IsBetweenPresses = false;

            if (!Repeats || !IsHeld)
            {
                return;
            }

            var releaseTime = RepeatTime - ui.InputSettings.RepeatInterval / 2;
            IsBetweenPresses = ui.Time >= releaseTime;

            var nextChange = IsBetweenPresses ? RepeatTime : releaseTime;
            ui.WakeAt(nextChange);
        }

        public override void OnClick(Ui ui, in InputEvent input)
        {
            base.OnClick(ui, input);

            if (FocusesMain)
            {
                Page!.FocusMain();
            }
        }

        public override bool Press(Ui ui, bool isByKey)
        {
            if (isByKey && FocusesMain && IsInToolbar)
            {
                Page!.FocusMain();
            }

            return base.Press(ui, isByKey);
        }

        public override void Draw(Painter painter)
        {
            var look = Look;

            if (IsBetweenPresses && look.State == ControlState.Pressed)
            {
                look = look with { State = ControlState.Hovered };
            }

            if (IsFlat)
            {
                painter.FlatButtonFrame(Place, look, isOn: IsSelected);
            }
            else
            {
                painter.ButtonFrame(Place, look, isOn: IsSelected);
            }

            // The first picture of a dialog has to show all icons
            var place = ContentPlace with { Width = IconSize, Height = IconSize };
            painter.ButtonIcon(place, Icon!, isUrgent: Dialog != null, isDisabled: Look.State == ControlState.Disabled);
        }
    }

    /// <summary>Shows a button with an icon, as high as one with a text. A click leaves the focus where it is.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="name">Name for the tooltip and automation.</param>
    /// <param name="icon">Icon to show.</param>
    /// <param name="focusesMain">Whether a click gives the focus to the main control of the page. In a toolbar, a key that presses the button does too.</param>
    /// <param name="repeats">Whether a mouse press counts at once, and repeats at the speed of a held key until the release.</param>
    /// <param name="isFlat">Whether the frame shows only under the pointer, as for the buttons of a <see cref="ToolRowControl.ToolRow"/>.</param>
    /// <returns>Whether the user pressed the button.</returns>
    public static bool IconButton(this Ui ui, string name, Icon icon, bool focusesMain = false, bool repeats = false, bool isFlat = false, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var button = Add(ui, name, icon, focusesMain, isFlat, file, line);
        button.Repeats = repeats;
        return button.IsClicked;
    }

    /// <summary>Shows a button with an icon that switches between on and off. A click leaves the focus where it is.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="name">Name for the tooltip and automation.</param>
    /// <param name="icon">Icon to show.</param>
    /// <param name="isOn">Whether the button is on, replaced after each change by the user.</param>
    /// <param name="focusesMain">Whether a click gives the focus to the main control of the page. In a toolbar, a key that presses the button does too.</param>
    /// <returns>Whether the user changed the button.</returns>
    public static bool ToggleButton(this Ui ui, string name, Icon icon, ref bool isOn, bool focusesMain = false, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
        => Add(ui, name, icon, focusesMain, isFlat: false, file, line).Toggle(ref isOn);

    private static State Add(Ui ui, string name, Icon icon, bool focusesMain, bool isFlat, string file, int line)
    {
        var padding = isFlat ? Theme.FlatPadding : Theme.FramePadding;
        var button = ui.Add<State>(Role.Button, name, file, line, new LayoutStyle { Padding = padding });

        button.IconSize = ui.FieldSize.Height;
        button.Icon = icon;
        button.IsFlat = isFlat;
        button.FocusesMain = focusesMain;
        return button;
    }
}
