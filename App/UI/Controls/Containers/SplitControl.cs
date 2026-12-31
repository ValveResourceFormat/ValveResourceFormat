using System.Drawing;
using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Panel at the left side of a view, with a splitter that changes the width.</summary>
public static class SplitControl
{
    /// <summary>Default for the smallest width of the panel, in pixels at 100% scale.</summary>
    private const int SmallestPanelWidth = 25;

    /// <summary>Smallest width of the rest in pixels at 100% scale. A wider panel shrinks for it, and gets the width back with the space.</summary>
    private const int SmallestRestWidth = 190;

    /// <summary>Layout of the panel and the rest, without a width.</summary>
    private static readonly LayoutStyle SideStyle = new() { Height = Sizing.Grow, IgnoresContent = true };

    internal sealed class LeftSide : Control
    {
        /// <summary>Width from the view at 100% scale, or the share of the split.</summary>
        public double Size { get; set; }

        /// <summary>Value of <see cref="Size"/> that the last input of the splitter has set, or null.</summary>
        public double? NewSize { get; set; }

        /// <summary>Smallest width at 100% scale.</summary>
        public int SmallestWidth { get; set; }

        /// <summary>Width in pixels, or null for a panel with a share.</summary>
        public int? PixelWidth { get; set; }

        public override int? WantedWidth => PixelWidth;
    }

    private sealed class Rest : Control
    {
        /// <summary>Whether the background is the lighter one of a list.</summary>
        public bool IsSoft { get; set; }

        public override void Draw(Painter painter)
        {
            if (IsSoft)
            {
                painter.Box(Place, Theme.Current.AppSoft);
            }
        }
    }

    private sealed class Splitter : Control
    {
        /// <summary>Time that the pointer rests on the splitter before the highlight shows, so that crossing it doesn't flash.</summary>
        private static readonly TimeSpan HighlightDelay = TimeSpan.FromMilliseconds(250);

        private Fade Highlight;

        /// <summary>Time at which <see cref="Highlight"/> begins to show below a resting pointer, or null without a pointer.</summary>
        private TimeSpan? HighlightTime;

        /// <summary>Panel that the splitter resizes.</summary>
        public LeftSide Panel { get; set; } = null!;

        /// <summary>Value of <see cref="LeftSide.Size"/> at the press.</summary>
        private double PressedSize;

        /// <summary>X of the press in pixels of the window.</summary>
        private int PressedX;

        /// <summary>Place of panel, splitter and rest together, in pixels of the window.</summary>
        private Rectangle SplitPlace => ((Control)Parent!).Place;

        /// <summary>Pixels for each unit of <see cref="LeftSide.Size"/>.</summary>
        private double PixelsPerUnit => Panel.PixelWidth == null ? SplitPlace.Width : Scale.Factor;

        private int SmallestPixels => Scale.ToPixels(Panel.SmallestWidth);

        /// <summary>Width of the panel in pixels that leaves <see cref="SmallestRestWidth"/> for the rest.</summary>
        private int LargestPixels => Math.Max(SplitPlace.Width - Place.Width - Scale.ToPixels(SmallestRestWidth), SmallestPixels);

        /// <summary>Part of the split that the panel takes, from 0 to 1.</summary>
        public override NumberInRange? NumberInRange
        {
            get
            {
                var part = (Place.X - SplitPlace.X) / (double)Math.Max(SplitPlace.Width, 1);
                return new NumberInRange(part, Smallest: 0, Largest: 1, IsWhole: false);
            }
        }

        public override bool TakesFocusAt(Point position) => false;

        public override bool DragsOutside => true;

        public override bool IsInteractive => true;

        public override PointerShape PointerShape => PointerShape.ResizeHorizontal;

        public override Rectangle PointerPlace => Rectangle.Inflate(Place, Scale.ToPixels(Theme.SmallSpacing), 0);

        public override void ClearResult() => Panel.NewSize = null;

        private void SetPixels(int pixels) => Panel.NewSize = Math.Clamp(pixels, SmallestPixels, LargestPixels) / PixelsPerUnit;

        /// <summary>Changes a size by a distance in pixels, which counts from the limit when the size is beyond.</summary>
        private void MoveFrom(double size, int distance)
        {
            var pixels = (int)Math.Round(size * PixelsPerUnit);
            SetPixels(Math.Clamp(pixels, SmallestPixels, LargestPixels) + distance);
        }

        public override bool OnInput(Ui ui, in InputEvent input)
        {
            switch (input.Kind)
            {
                case InputKind.ButtonPressed:
                    PressedX = input.Position.X;
                    PressedSize = Panel.Size;
                    return false;

                case InputKind.PointerMoved:
                    MoveFrom(PressedSize, input.Position.X - PressedX);
                    return true;

                case InputKind.KeyPressed when input.Key == Key.Escape && IsHeld:
                    Panel.NewSize = PressedSize;
                    return true;

                case InputKind.KeyPressed when input.Modifiers == KeyModifiers.None:
                    return PressKey(input.Key);

                default:
                    return false;
            }
        }

        private bool PressKey(Key key)
        {
            switch (key)
            {
                case Key.Left:
                    MoveFrom(Panel.Size, -Scale.ToPixels(1));
                    return true;

                case Key.Right:
                    MoveFrom(Panel.Size, Scale.ToPixels(1));
                    return true;

                case Key.Home:
                    SetPixels(SmallestPixels);
                    return true;

                case Key.End:
                    SetPixels(LargestPixels);
                    return true;

                default:
                    return false;
            }
        }

        public override bool OnAction(Ui ui, ControlAction action, string? value)
        {
            if (action != ControlAction.Set || !EditedNumber.TryParse(value, isWhole: false, out var part))
            {
                return false;
            }

            SetPixels((int)Math.Round(part * SplitPlace.Width));
            return true;
        }

        public override void Animate(Ui ui) => Highlight.Update(ui, IsHighlighted(ui), isAtOnce: IsHeld);

        /// <summary>Whether the splitter is dragged, has the focus, or is below a resting pointer. Requests a frame for the end of the delay.</summary>
        private bool IsHighlighted(Ui ui)
        {
            if (IsHeld || Look.HasFocusRing)
            {
                // No delay after the release
                HighlightTime = ui.Time;
                return true;
            }

            if (Look.State != ControlState.Hovered)
            {
                HighlightTime = null;
                return false;
            }

            HighlightTime ??= ui.Time + HighlightDelay;

            if (ui.Time < HighlightTime)
            {
                ui.WakeAt(HighlightTime.Value);
                return false;
            }

            return true;
        }

        public override void Draw(Painter painter)
        {
            if (Highlight.Strength > 0)
            {
                painter.Box(Place, Highlight.Apply(Theme.Current.Accent));
            }
        }
    }

    /// <summary>Fills the free space with a <see cref="Panel"/> at the left and a <see cref="SplitRest"/> beside it.</summary>
    public static Scope Split(this Ui ui, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var style = new LayoutStyle { Arrangement = Arrangement.Row, Width = Sizing.Grow, Height = Sizing.Grow, IgnoresContent = true };
        return ui.Enter(ui.Add<Control>(Role.Group, string.Empty, file, line, style), file, line);
    }

    /// <summary>
    /// Arranges the content of a panel from top to bottom, and ends with a splitter at the right.
    /// The mouse drags the splitter, and the arrow keys move it. Escape takes back a drag.
    /// </summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="name">Name of the splitter for automation.</param>
    /// <param name="width">Width in pixels at 100% scale, replaced after each change by the user.</param>
    /// <param name="smallestWidth">Lower limit of the width. The user can close a panel with 0, which hides the content.</param>
    public static PanelScope Panel(this Ui ui, string name, ref float width, int smallestWidth = SmallestPanelWidth, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var panel = AddPanel(ui, new Sizing(Grows: true, smallestWidth), file, line);
        width = (float?)panel.NewSize ?? width;
        panel.Size = width;
        panel.PixelWidth = ui.Scale.ToPixels(width);
        panel.IsFolded = panel.PixelWidth == 0;
        return new PanelScope(ui, ui.Enter(panel, file, line), panel, name, file, line);
    }

    /// <summary>Arranges content like <see cref="Panel"/>, but both sides keep their share when the space changes.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="name">Name of the splitter for automation.</param>
    /// <param name="share">Part of the split that the panel takes, from 0 to 1. Replaced after each change by the user.</param>
    /// <param name="smallestWidth">Lower limit of the width in pixels at 100% scale.</param>
    public static PanelScope PanelWithShare(this Ui ui, string name, ref double share, int smallestWidth = SmallestPanelWidth, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var panel = AddPanel(ui, new Sizing(Grows: true, smallestWidth, Share: share), file, line);

        // The layout gets the new share in the next build, which is the one that shows
        share = panel.NewSize ?? share;
        panel.Size = share;
        return new PanelScope(ui, ui.Enter(panel, file, line), panel, name, file, line);
    }

    private static LeftSide AddPanel(Ui ui, Sizing width, string file, int line)
    {
        var panel = ui.Add<LeftSide>(Role.Group, string.Empty, file, line, SideStyle with { Width = width });
        panel.SmallestWidth = width.Smallest;
        return panel;
    }

    internal static void AddSplitter(Ui ui, LeftSide panel, string name, string file, int line)
    {
        var style = new LayoutStyle { Width = Sizing.Fixed(Theme.SmallSpacing), Height = Sizing.Grow };
        ui.Add<Splitter>(Role.Separator, name, file, line, style).Panel = panel;
    }

    /// <summary>Arranges content from top to bottom in the space that a panel leaves free.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="isSoft">Whether the background is the lighter one of a list.</param>
    public static Scope SplitRest(this Ui ui, bool isSoft = false, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var width = new Sizing(Grows: true, SmallestRestWidth);
        var rest = ui.Add<Rest>(Role.Group, string.Empty, file, line, SideStyle with { Width = width });
        rest.IsSoft = isSoft;
        return ui.Enter(rest, file, line);
    }
}
