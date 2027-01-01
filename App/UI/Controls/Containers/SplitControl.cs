using System.Drawing;
using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Panel at one side of a view, with a splitter that changes the size.</summary>
public static class SplitControl
{
    /// <summary>Default for the smallest size of the panel and of the rest, in pixels at 100% scale.</summary>
    public const int SmallestSideSize = 25;

    /// <summary>Smallest width of a split that shows both sides and the splitter, in pixels at 100% scale.</summary>
    public const int SmallestWidth = 2 * SmallestSideSize + Theme.SmallSpacing;

    /// <summary>Panel, splitter and rest together.</summary>
    private sealed class Sides : Control
    {
        /// <summary>Smallest size of the rest at 100% scale.</summary>
        public int SmallestRestSize { get; set; }

        public PanelSide PanelSide { get; set; }

        /// <summary>Whether the panel, the splitter and the rest are below each other.</summary>
        public bool IsVertical => PanelSide == PanelSide.Top;

        /// <summary>Creates the layout of a part that takes the whole size across.</summary>
        /// <param name="size">Width, or height while <see cref="IsVertical"/>.</param>
        public LayoutStyle CreateStyle(Sizing size) => new()
        {
            Width = IsVertical ? Sizing.Grow : size,
            Height = IsVertical ? size : Sizing.Grow,
            IgnoresContent = true,
        };
    }

    internal sealed class SidePanel : Control
    {
        /// <summary>Size from the view at 100% scale, or the share of the split.</summary>
        public double Size { get; set; }

        /// <summary>Value of <see cref="Size"/> that the last input of the splitter has set, or null.</summary>
        public double? NewSize { get; set; }

        /// <summary>Smallest size at 100% scale.</summary>
        public int SmallestSize { get; set; }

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
        public SidePanel Panel { get; set; } = null!;

        /// <summary>Value of <see cref="SidePanel.Size"/> at the press.</summary>
        private double PressedSize;

        /// <summary>X or Y of the press in pixels of the window.</summary>
        private int PressedAt;

        private Sides Sides => (Sides)Parent!;

        /// <summary>Width or height of <see cref="Sides"/> in pixels.</summary>
        private int SplitSize => Sides.IsVertical ? Sides.Place.Height : Sides.Place.Width;

        /// <summary>Distance of the splitter from the left or top of <see cref="Sides"/> in pixels.</summary>
        private int Distance => Sides.IsVertical ? Place.Y - Sides.Place.Y : Place.X - Sides.Place.X;

        private int Thickness => Sides.IsVertical ? Place.Height : Place.Width;

        /// <summary>Pixels for each unit of <see cref="SidePanel.Size"/>.</summary>
        private double PixelsPerUnit => Panel.PixelWidth == null ? SplitSize : Scale.Factor;

        private int SmallestPixels => Scale.ToPixels(Panel.SmallestSize);

        /// <summary>Size of the panel in pixels that leaves <see cref="Sides.SmallestRestSize"/> for the rest.</summary>
        private int LargestPixels => Math.Max(SplitSize - Thickness - Scale.ToPixels(Sides.SmallestRestSize), SmallestPixels);

        /// <summary><see cref="Distance"/> as a part of the split from 0 to 1.</summary>
        public override NumberInRange? NumberInRange
        {
            get
            {
                var part = Distance / (double)Math.Max(SplitSize, 1);
                return new NumberInRange(part, Smallest: 0, Largest: 1, IsWhole: false);
            }
        }

        public override bool TakesFocusAt(Point position) => false;

        public override bool DragsOutside => true;

        public override bool IsInteractive => true;

        public override PointerShape PointerShape => Sides.IsVertical ? PointerShape.ResizeVertical : PointerShape.ResizeHorizontal;

        public override Rectangle PointerPlace
        {
            get
            {
                var spacing = Scale.ToPixels(Theme.SmallSpacing);
                return Sides.IsVertical ? Rectangle.Inflate(Place, 0, spacing) : Rectangle.Inflate(Place, spacing, 0);
            }
        }

        public override void ClearResult() => Panel.NewSize = null;

        private void SetPixels(int pixels) => Panel.NewSize = Math.Clamp(pixels, SmallestPixels, LargestPixels) / PixelsPerUnit;

        private int GetPosition(Point point) => Sides.IsVertical ? point.Y : point.X;

        /// <summary>Moves the splitter to a <see cref="Distance"/>, or to the closest limit.</summary>
        private void MoveTo(int distance)
        {
            var pixels = Sides.PanelSide == PanelSide.Right ? SplitSize - Thickness - distance : distance;
            SetPixels(pixels);
        }

        /// <summary>Moves the splitter from the place for a size, or from the limit when the size is beyond.</summary>
        /// <param name="size">Value of <see cref="SidePanel.Size"/>.</param>
        /// <param name="distance">Distance to the right or down in pixels.</param>
        private void MoveFrom(double size, int distance)
        {
            var pixels = (int)Math.Round(size * PixelsPerUnit);
            var change = Sides.PanelSide == PanelSide.Right ? -distance : distance;
            SetPixels(Math.Clamp(pixels, SmallestPixels, LargestPixels) + change);
        }

        public override bool OnInput(Ui ui, in InputEvent input)
        {
            switch (input.Kind)
            {
                case InputKind.ButtonPressed:
                    PressedAt = GetPosition(input.Position);
                    PressedSize = Panel.Size;
                    return false;

                case InputKind.PointerMoved:
                    MoveFrom(PressedSize, GetPosition(input.Position) - PressedAt);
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
                case Key.Left when !Sides.IsVertical:
                case Key.Up when Sides.IsVertical:
                    MoveFrom(Panel.Size, -Scale.ToPixels(1));
                    return true;

                case Key.Right when !Sides.IsVertical:
                case Key.Down when Sides.IsVertical:
                    MoveFrom(Panel.Size, Scale.ToPixels(1));
                    return true;

                case Key.Home:
                    MoveTo(0);
                    return true;

                case Key.End:
                    MoveTo(SplitSize);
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

            MoveTo((int)Math.Round(part * SplitSize));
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

    /// <summary>Fills the free space with a <see cref="Panel"/> and then a <see cref="SplitRest"/> beside it.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="smallestRestSize">Smallest size of the rest in pixels at 100% scale. A larger panel shrinks for the rest, and gets the size back with the space.</param>
    /// <param name="panelSide">Side of the panel. The Tab key always comes to the panel first.</param>
    public static Scope Split(this Ui ui, int smallestRestSize = SmallestSideSize, PanelSide panelSide = PanelSide.Left, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var style = new LayoutStyle
        {
            Arrangement = panelSide == PanelSide.Top ? Arrangement.Column : Arrangement.Row,
            Width = Sizing.Grow,
            Height = Sizing.Grow,
            IgnoresContent = true,
            IsReversed = panelSide == PanelSide.Right,
        };

        var sides = ui.Add<Sides>(Role.Group, string.Empty, file, line, style);
        sides.SmallestRestSize = smallestRestSize;
        sides.PanelSide = panelSide;
        return ui.Enter(sides, file, line);
    }

    /// <summary>Gets the width of the open split in pixels at 100% scale, or 0 before the first layout.</summary>
    public static float GetSplitWidth(this Ui ui) => ((Sides)ui.Parent).Place.Width / ui.Scale.Factor;

    /// <summary>
    /// Arranges the content of a panel from top to bottom, and ends with a splitter at the inner side. Not for a panel at the top.
    /// The mouse drags the splitter, and the arrow keys move it. Escape takes back a drag.
    /// </summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="name">Name of the splitter for automation.</param>
    /// <param name="width">Width in pixels at 100% scale, replaced after each change by the user.</param>
    /// <param name="smallestWidth">Lower limit of the width. The user can close a panel with 0, which hides the content.</param>
    public static PanelScope Panel(this Ui ui, string name, ref float width, int smallestWidth = SmallestSideSize, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var panel = AddPanel(ui, new Sizing(Grows: true, smallestWidth), file, line);
        width = (float?)panel.NewSize ?? width;
        panel.Size = width;
        panel.PixelWidth = ui.Scale.ToPixels(width);
        panel.IsFolded = panel.PixelWidth == 0;
        return new PanelScope(ui, ui.Enter(panel, file, line), panel, name, file, line);
    }

    /// <summary>Arranges content like <see cref="Panel"/>, but both sides keep their share when the space changes. Also for a panel at the top.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="name">Name of the splitter for automation.</param>
    /// <param name="share">Part of the split that the panel takes, from 0 to 1. Replaced after each change by the user.</param>
    /// <param name="smallestSize">Lower limit of the width or height in pixels at 100% scale.</param>
    public static PanelScope PanelWithShare(this Ui ui, string name, ref double share, int smallestSize = SmallestSideSize, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var panel = AddPanel(ui, new Sizing(Grows: true, smallestSize, Share: share), file, line);

        // The layout gets the new share in the next build, which is the one that shows
        share = panel.NewSize ?? share;
        panel.Size = share;
        return new PanelScope(ui, ui.Enter(panel, file, line), panel, name, file, line);
    }

    private static SidePanel AddPanel(Ui ui, Sizing size, string file, int line)
    {
        var sides = (Sides)ui.Parent;
        var panel = ui.Add<SidePanel>(Role.Group, string.Empty, file, line, sides.CreateStyle(size));
        panel.SmallestSize = size.Smallest;
        return panel;
    }

    internal static void AddSplitter(Ui ui, SidePanel panel, string name, string file, int line)
    {
        var sides = (Sides)ui.Parent;
        var style = sides.CreateStyle(Sizing.Fixed(Theme.SmallSpacing));
        ui.Add<Splitter>(Role.Separator, name, file, line, style).Panel = panel;
    }

    /// <summary>Arranges content from top to bottom in the space that a panel leaves free.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="isSoft">Whether the background is the lighter one of a list.</param>
    public static Scope SplitRest(this Ui ui, bool isSoft = false, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var sides = (Sides)ui.Parent;
        var size = new Sizing(Grows: true, sides.SmallestRestSize);
        var rest = ui.Add<Rest>(Role.Group, string.Empty, file, line, sides.CreateStyle(size));
        rest.IsSoft = isSoft;
        return ui.Enter(rest, file, line);
    }
}
