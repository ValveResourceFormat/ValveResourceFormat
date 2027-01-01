using System.Drawing;
using System.Globalization;
using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;
using ValveResourceFormat.UI.Text;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Flat button that opens controls in a popover.</summary>
public static class PopoverButtonControl
{
    /// <summary>Smallest width, and height, of the mark with the number, in pixels at 100% scale.</summary>
    private const int MarkSize = 14;

    private sealed class State : PressableControl
    {
        /// <summary>Icon of the button, or null for an arrow.</summary>
        public Icon? Icon { get; set; }

        /// <summary>Height of the content in pixels, and the width of an icon.</summary>
        public int ContentHeight { get; set; }

        /// <summary>Callback that builds the controls of the popover. Set in each build.</summary>
        public Action<Ui>? Content { get; set; }

        public bool IsOpen { get; set; }

        /// <summary>Number at the corner. 0 shows none.</summary>
        public int Number
        {
            get;
            set
            {
                if (field != value)
                {
                    field = value;
                    NumberText = value == 0 ? null : value.ToString(CultureInfo.InvariantCulture);
                }
            }
        }

        private string? NumberText;

        private ShapedText? ShapedNumber;

        public override string? Value => NumberText;

        public override bool? IsExpanded => IsOpen;

        protected override ReadOnlySpan<char> HiddenText => Name;

        public override PointerShape PointerShape => PointerShape.Hand;

        public override bool TakesFocusAt(Point position) => false;

        public override void BeforeBuild() => Content = null;

        public override Measurement Measure(int width)
        {
            var shownWidth = Icon == null ? Scale.ToPixels(Theme.ArrowSize) : ContentHeight;
            return new Measurement(shownWidth, ContentHeight, smallestWidth: shownWidth);
        }

        public override bool Press(Ui ui, bool isByKey)
        {
            ui.Layers.Open(new Popover(this, Content!));
            return base.Press(ui, isByKey);
        }

        public override void Draw(Painter painter)
        {
            var isDisabled = Look.State == ControlState.Disabled;
            painter.FlatButtonFrame(Place, Look, isOn: IsOpen);

            if (Icon == null)
            {
                var color = isDisabled ? Theme.Current.DisabledFrameLine : Theme.Current.Contrast;
                painter.Chevron(ContentPlace.CenterY(ContentPlace.Width), pointsDown: true, color);
                return;
            }

            painter.ButtonIcon(ContentPlace, Icon, isDisabled: isDisabled);

            if (NumberText != null)
            {
                DrawNumber(painter);
            }
        }

        private void DrawNumber(Painter painter)
        {
            var fontSize = Scale.ToFontPixels(TextSize.Small);
            var height = Scale.ToPixels(MarkSize);
            ShapedNumber = painter.Shape(NumberText, ShapedNumber);
            var width = Math.Max(ShapedNumber.Measure(fontSize, int.MaxValue).Width + Scale.ToPixels(Theme.SmallSpacing), height);
            var place = new Rectangle(Place.Right - width + Scale.ToPixels(Theme.ThinSpacing), Place.Top - Scale.ToPixels(Theme.ThinSpacing), width, height);

            painter.Box(place, Theme.Current.Accent, MarkSize / 2);
            painter.CenteredText(place, ShapedNumber, fontSize, Theme.CheckMark);
        }
    }

    /// <summary>Shows a button with an icon that opens a popover below. A click leaves the focus where it is.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="name">Name for the tooltip and automation, also of the popover.</param>
    /// <param name="icon">Icon to show.</param>
    /// <param name="number">Number at the corner, such as the one of active filters. 0 shows none.</param>
    /// <param name="build">Callback that builds the controls of the popover after the content. The same in each build, or the build allocates.</param>
    /// <returns>Whether the popover opens now.</returns>
    public static bool PopoverButton(this Ui ui, string name, Icon icon, int number, Action<Ui> build, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
        => Add(ui, name, icon, number, build, Theme.FlatPadding, file, line);

    /// <summary>Shows a narrow button with an arrow that opens a popover below.</summary>
    /// <inheritdoc cref="PopoverButton"/>
    public static bool PopoverArrow(this Ui ui, string name, Action<Ui> build, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
        => Add(ui, name, icon: null, number: 0, build, Theme.FlatPadding with { Left = Theme.SmallSpacing, Right = Theme.SmallSpacing }, file, line);

    /// <summary>Closes the open popover. Call inside of its callback, for a control that ends the choice.</summary>
    public static void ClosePopover(this Ui ui) => ui.Layers.TopDialog!.Cancel();

    private static bool Add(Ui ui, string name, Icon? icon, int number, Action<Ui> build, Edges padding, string file, int line)
    {
        var button = ui.Add<State>(Role.Button, name, file, line, new LayoutStyle { Padding = padding });

        button.Icon = icon;
        button.Number = number;
        button.Content = build;
        button.ContentHeight = ui.FieldSize.Height;
        button.IsOpen = ui.Layers.Popover?.Opener == button;
        return button.IsClicked;
    }
}
