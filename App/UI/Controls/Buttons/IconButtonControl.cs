using System.Drawing;
using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Button with an icon in place of a text.</summary>
public static class IconButtonControl
{
    /// <summary>Distance that the picture reaches into the padding at each side, in pixels at 100% scale. The files have free space around it.</summary>
    private const int IconOverlap = Theme.ThinSpacing;

    private sealed class State : PressableControl
    {
        public Icon? Icon { get; set; }

        /// <summary>Width and height of the icon in the layout, in pixels.</summary>
        public int IconSize { get; set; }

        /// <summary>Whether a click gives the focus to the main control of the page.</summary>
        public bool FocusesMain { get; set; }

        protected override ReadOnlySpan<char> HiddenText => Name;

        public override PointerShape PointerShape => PointerShape.Hand;

        public override bool TakesFocusAt(Point position) => !FocusesMain && base.TakesFocusAt(position);

        public override Measurement Measure(int width) => new(IconSize, IconSize, smallestWidth: IconSize);

        public override void OnClick(Ui ui, in InputEvent input)
        {
            base.OnClick(ui, input);

            if (FocusesMain)
            {
                Page!.FocusMain();
            }
        }

        public override void Draw(Painter painter)
        {
            var place = ContentPlace with { Width = IconSize, Height = IconSize };
            var overlap = painter.Scale.ToPixels(IconOverlap);
            place.Inflate(overlap, overlap);

            painter.ButtonFrame(Place, Look, isOn: IsSelected);

            // The first picture of a dialog has to show all icons
            painter.Icon(place, Icon!, isUrgent: Dialog != null, isDisabled: Look.State == ControlState.Disabled);
        }
    }

    /// <summary>Shows a button with an icon, as high as one with a text.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="name">Name for the tooltip and automation.</param>
    /// <param name="icon">Icon to show.</param>
    /// <param name="focusesMain">Whether a click gives the focus to the main control of the page, and not to the button.</param>
    /// <returns>Whether the user pressed the button.</returns>
    public static bool IconButton(this Ui ui, string name, Icon icon, bool focusesMain = false, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
        => Add(ui, name, icon, focusesMain, file, line).IsClicked;

    /// <summary>Shows a button with an icon that switches between on and off.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="name">Name for the tooltip and automation.</param>
    /// <param name="icon">Icon to show.</param>
    /// <param name="isOn">Whether the button is on, replaced after each change by the user.</param>
    /// <param name="focusesMain">Whether a click gives the focus to the main control of the page, and not to the button.</param>
    /// <returns>Whether the user changed the button.</returns>
    public static bool ToggleButton(this Ui ui, string name, Icon icon, ref bool isOn, bool focusesMain = false, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
        => Add(ui, name, icon, focusesMain, file, line).Toggle(ref isOn);

    private static State Add(Ui ui, string name, Icon icon, bool focusesMain, string file, int line)
    {
        var button = ui.Add<State>(Role.Button, name, file, line, new LayoutStyle { Padding = Theme.FramePadding });

        button.IconSize = ui.FieldSize.Height;
        button.Icon = icon;
        button.FocusesMain = focusesMain;
        return button;
    }
}
