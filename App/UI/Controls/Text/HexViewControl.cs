using System.Drawing;
using System.Globalization;
using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Bytes of any length as hexadecimal digits and characters, which the user scrolls.</summary>
public static class HexViewControl
{
    /// <summary>Lowest height in pixels at 100% scale, for a view inside of a scroll area.</summary>
    private const int SmallestHeight = 100;

    private sealed class State : Control
    {
        private const int BytesPerRow = 16;

        private const int OffsetDigits = 8;

        /// <summary>Number of cells for the bytes of a row, with two digits each and a free cell in the middle.</summary>
        private const int ByteCells = BytesPerRow * 2 + 1;

        /// <summary>Number of cells that Left and Right scroll, which is a byte.</summary>
        private const int KeyCells = 2;

        private readonly ScrollbarPair Scrollbars = new();

        /// <summary>Bytes from the view. Empty after a build that left out the control.</summary>
        private ReadOnlyMemory<byte> Bytes;

        /// <summary>Font size in pixels per em.</summary>
        private int FontSize;

        /// <summary>Size of a character in pixels.</summary>
        private Size Cell;

        /// <summary>Place of the offsets in the last painted build, in pixels of the window.</summary>
        private Rectangle Offsets;

        /// <summary>Place of bytes and characters in the last painted build, in pixels of the window.</summary>
        private Rectangle RowsArea;

        /// <summary>Distance in pixels from the left end of a row to the first byte.</summary>
        private int BytesLeft;

        /// <summary>Distance in pixels from the left end of a row to the first character.</summary>
        private int CharactersLeft;

        private Scrollbar Vertical => Scrollbars.Vertical;

        private Scrollbar Horizontal => Scrollbars.Horizontal;

        /// <summary>Offsets and rows without the scrollbars.</summary>
        private Rectangle View => Rectangle.Union(Offsets, RowsArea);

        public override bool HasRows => Total > 0;

        public override bool IsInteractive => true;

        public override bool DragsOutside => true;

        public override bool TakesWheel => Scrollbars.CanScroll;

        public override bool TakesFocusAt(Point position) => View.Contains(position);

        /// <summary>Distance in pixels that the rows are scrolled down.</summary>
        public override int ScrollPosition => (int)Math.Round(Vertical.Offset * Cell.Height);

        public override int ScrollRange => (int)Math.Round(Vertical.Range * Cell.Height);

        public override void BeforeBuild()
        {
            Bytes = default;
            Total = 0;
        }

        /// <summary>Sets the bytes. Call in each build.</summary>
        public void Update(Ui ui, ReadOnlyMemory<byte> bytes)
        {
            Bytes = bytes;
            Total = (bytes.Length + BytesPerRow - 1) / BytesPerRow;
            FontSize = ui.Scale.ToFontPixels(TextSize.Normal);
            Cell = ui.Fonts.GetCodeCell(FontSize);
            Scrollbars.Update(ui, IsHeld);
        }

        public override bool OnInput(Ui ui, in InputEvent input)
        {
            switch (input.Kind)
            {
                case InputKind.WheelTurned when !IsHeld:
                    Scrollbars.Turn(ui, input);
                    return false;

                case InputKind.KeyPressed:
                    return PressKey(ui, input);

                case InputKind.ButtonPressed:
                    Scrollbars.Press(ui, input);
                    return true;

                case InputKind.PointerMoved when Scrollbars.IsPressed:
                    Scrollbars.Drag(input.Position);
                    return false;

                default:
                    return false;
            }
        }

        private bool PressKey(Ui ui, in InputEvent input)
        {
            var isCtrl = input.Modifiers == KeyModifiers.Ctrl;

            if (input.Modifiers != KeyModifiers.None && !isCtrl)
            {
                return false;
            }

            switch (input.Key)
            {
                case Key.Left when !isCtrl:
                    Horizontal.MoveTo(ui, Horizontal.Offset - KeyCells);
                    return true;

                case Key.Right when !isCtrl:
                    Horizontal.MoveTo(ui, Horizontal.Offset + KeyCells);
                    return true;

                case Key.PageUp or Key.PageDown when isCtrl:
                    return false;

                default:
                    return Vertical.PressKey(ui, input.Key, step: 1);
            }
        }

        public override bool OnAction(Ui ui, ControlAction action, string? value) => Vertical.Act(ui, action, step: 1);

        public override void Animate(Ui ui)
        {
            Arrange(ui.Scale);
            Scrollbars.Show();
        }

        /// <summary>Divides <see cref="Control.Place"/> into offsets, rows and the scrollbars that the rows need.</summary>
        private void Arrange(Scale scale)
        {
            var space = scale.ToPixels(Theme.Spacing);
            BytesLeft = space;
            CharactersLeft = BytesLeft + ByteCells * Cell.Width + scale.ToPixels(Theme.LargeSpacing);

            var rowWidth = CharactersLeft + BytesPerRow * Cell.Width + space;

            // A free cell keeps the offsets away from the edge
            var offsetsWidth = (OffsetDigits + 1) * Cell.Width + scale.ToPixels(Theme.SmallSpacing);
            var freePlace = Place with { X = Place.X + offsetsWidth, Width = Math.Max(Place.Width - offsetsWidth, 0) };
            RowsArea = Scrollbars.Arrange(freePlace, Total, rowWidth, Cell, scale);
            Offsets = new Rectangle(Place.X, Place.Y, offsetsWidth, RowsArea.Height);
        }

        public override void Draw(Painter painter)
        {
            var theme = Theme.Current;
            var edge = painter.LineWidth;

            painter.Box(Offsets with { Height = Place.Height }, theme.Border);
            painter.Box(new Rectangle(Offsets.Right - edge, Place.Y, edge, Place.Height), theme.App);

            var shownTop = (long)Math.Round(Vertical.ShownOffset * Cell.Height);
            var shownLeft = (int)Math.Round(Horizontal.ShownOffset * Cell.Width);
            var firstRow = (int)(shownTop / Cell.Height);
            var firstTop = RowsArea.Top - (int)(shownTop % Cell.Height);

            // Round up, because the last row can be cut
            var shownRows = (RowsArea.Bottom - firstTop + Cell.Height - 1) / Cell.Height;
            var endRow = Math.Min(firstRow + shownRows, Total);

            painter.ClipTo(View);

            for (var row = firstRow; row < endRow; row++)
            {
                DrawOffset(painter, row, firstTop + (row - firstRow) * Cell.Height);
            }

            painter.ClipTo(RowsArea);

            for (var row = firstRow; row < endRow; row++)
            {
                DrawBytes(painter, row, new Point(RowsArea.Left - shownLeft, firstTop + (row - firstRow) * Cell.Height));
            }

            painter.ReplaceClip(Clip);
            Scrollbars.Draw(painter, isHovered: Look.State == ControlState.Hovered);

            if (Look.HasFocusRing)
            {
                painter.Border(Place, theme.FocusedFrameLine);
            }
        }

        private void DrawOffset(Painter painter, int row, int top)
        {
            Span<char> digits = stackalloc char[OffsetDigits];
            FormatOffset(row, digits);
            painter.CodeText(new Point(Offsets.Left + Cell.Width, top), digits, Cell.Width, FontSize, new TextStyle(Theme.Current.LineNumber));
        }

        /// <summary>Draws the bytes and characters of a row.</summary>
        /// <param name="painter">Painter of the control.</param>
        /// <param name="row">Index of an existing row.</param>
        /// <param name="position">Upper left corner of the row, which is outside of <see cref="RowsArea"/> when scrolled.</param>
        private void DrawBytes(Painter painter, int row, Point position)
        {
            var bytes = GetBytes(row);
            var style = new TextStyle(Theme.Current.Contrast);

            Span<char> digits = stackalloc char[ByteCells];
            FormatBytes(bytes, digits);
            painter.CodeText(position with { X = position.X + BytesLeft }, digits, Cell.Width, FontSize, style);

            Span<char> characters = stackalloc char[bytes.Length];
            FormatCharacters(bytes, characters);
            painter.CodeText(position with { X = position.X + CharactersLeft }, characters, Cell.Width, FontSize, style);
        }

        /// <summary>Gets the bytes of a row, which are fewer in the last one.</summary>
        private ReadOnlySpan<byte> GetBytes(int row)
        {
            var rest = Bytes.Span[(row * BytesPerRow)..];
            return rest[..Math.Min(rest.Length, BytesPerRow)];
        }

        private static void FormatOffset(int row, Span<char> text)
            => (row * BytesPerRow).TryFormat(text, out _, "X8", CultureInfo.InvariantCulture);

        /// <summary>Writes two digits for each byte, and spaces in the middle and behind a short row.</summary>
        private static void FormatBytes(ReadOnlySpan<byte> bytes, Span<char> text)
        {
            const int Half = BytesPerRow / 2;
            var firstHalf = bytes[..Math.Min(bytes.Length, Half)];

            text.Fill(' ');
            Convert.TryToHexString(firstHalf, text, out _);
            Convert.TryToHexString(bytes[firstHalf.Length..], text[(Half * 2 + 1)..], out _);
        }

        /// <summary>Writes each byte as a character of Latin-1, or as a dot when the character can't be seen.</summary>
        private static void FormatCharacters(ReadOnlySpan<byte> bytes, Span<char> text)
        {
            const char SoftHyphen = '\u00AD';

            for (var i = 0; i < bytes.Length; i++)
            {
                var character = (char)bytes[i];
                var isHidden = char.IsControl(character) || character == SoftHyphen;
                text[i] = isHidden ? '.' : character;
            }
        }

        public override RowEntry DescribeRow(int row)
        {
            var bytes = GetBytes(row);

            Span<char> offset = stackalloc char[OffsetDigits];
            FormatOffset(row, offset);
            Span<char> digits = stackalloc char[ByteCells];
            FormatBytes(bytes, digits);
            Span<char> characters = stackalloc char[bytes.Length];
            FormatCharacters(bytes, characters);

            return new RowEntry(row, $"{offset} {digits} {characters}") { Bounds = GetVisiblePlace(row) };
        }

        /// <summary>Gets the visible part of a row at the end of any scrolling, or null out of view.</summary>
        private Rectangle? GetVisiblePlace(int row)
        {
            // The distance to a far row can exceed int
            var top = Math.Clamp((row - Vertical.Offset) * Cell.Height, -Cell.Height, RowsArea.Height);
            var place = View with { Y = View.Y + (int)Math.Round(top), Height = Cell.Height };
            var visible = Rectangle.Intersect(place, Rectangle.Intersect(View, Clip));
            return visible.HasArea() ? visible : null;
        }
    }

    /// <summary>Shows bytes that can't be edited, and grows into all free space in both directions.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="name">Name for automation.</param>
    /// <param name="bytes">Bytes to show. Other bytes keep the scroll position, unless they are in another <see cref="Ui.Item"/>.</param>
    public static void HexView(this Ui ui, string name, ReadOnlyMemory<byte> bytes, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var style = new LayoutStyle { Width = Sizing.Grow, Height = new Sizing(Grows: true, SmallestHeight) };
        ui.Add<State>(Role.Grid, name, file, line, style).Update(ui, bytes);
    }
}
