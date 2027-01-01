using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using SDL;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace Tests.Viewer
{
    /// <summary>Tests of several selected rows and of the column widths in a table.</summary>
    public sealed class TableSelectionTest : IDisposable
    {
        private const SDL_Keymod Ctrl = SDL_Keymod.SDL_KMOD_LCTRL;
        private const SDL_Keymod Shift = SDL_Keymod.SDL_KMOD_LSHIFT;

        private static readonly Size WindowSize = new(400, 200);

        private static readonly TableColumn<int> Number = new("Number", static (item, ref text) => text.AppendFormatted(item))
        {
            Comparison = static (first, second) => first.CompareTo(second),
        };

        private static readonly TableColumn<int> LastDigit = new("Digit", static (item, ref text) => text.AppendFormatted(item % 10))
        {
            UsualText = "0",
            HideOrder = 1,
        };

        private readonly TestTable Table = new(WindowSize, [Number, LastDigit]);

        private TestInput Input => Table.App.Input;

        /// <summary>Selected items in the order of the rows, and the focused one behind them.</summary>
        private string Selection
        {
            get
            {
                var focused = Table.Entry.GetRows(0, Table.Entry.Total).Find(static row => row.IsFocused)!.Text;
                return $"{string.Join(' ', Table.Rows.GetSelectedItems())} | {focused}";
            }
        }

        public void Dispose() => Table.Dispose();

        private void Show(int count) => Table.Show([.. Enumerable.Range(1, count)]);

        private Point GetRowMiddle(int row)
        {
            var place = Table.Entry.GetRows(row, 1).Single().Bounds!.Value;
            return place.Location + place.Size / 2;
        }

        private void DoubleClick(Point position)
        {
            Input.Click(position);
            Input.Click(position);
            Table.RunFrame();
        }

        private void Click(int row, SDL_Keymod modifiers = SDL_Keymod.SDL_KMOD_NONE, SDLButton button = SDLButton.SDL_BUTTON_LEFT)
        {
            Input.Held = modifiers;
            Input.Click(GetRowMiddle(row), button);
            Input.Held = SDL_Keymod.SDL_KMOD_NONE;
            Table.RunFrame();
        }

        /// <summary>Drags from a position without releasing the button.</summary>
        private void Drag(Point from, Point to)
        {
            Input.MoveTo(from);
            Input.Press();
            Input.MoveTo(to);
            Table.RunFrame();
        }

        private void Release()
        {
            Input.Release();
            Table.RunFrame();
        }

        [Test]
        public async Task ClicksSelectSeveralRows()
        {
            Show(6);
            Click(1);
            Click(3, Ctrl);
            await Assert.That(Selection).IsEqualTo("2 4 | 4");
            Click(5, Shift);
            await Assert.That(Selection).IsEqualTo("4 5 6 | 6");

            // The range still begins at the same row
            Click(2, Shift);
            await Assert.That(Selection).IsEqualTo("3 4 | 3");
            Click(0, Ctrl);
            Click(1, Ctrl | Shift);
            await Assert.That(Selection).IsEqualTo("1 2 3 4 | 2");
            Click(2, Ctrl);
            await Assert.That(Selection).IsEqualTo("1 2 4 | 3");

            // The right button keeps a selected row with the others
            Click(3, button: SDLButton.SDL_BUTTON_RIGHT);
            await Assert.That(Selection).IsEqualTo("1 2 4 | 4");
            Click(4, Shift, SDLButton.SDL_BUTTON_RIGHT);
            await Assert.That(Selection).IsEqualTo("5 | 5");
        }

        [Test]
        public async Task KeysSelectSeveralRows()
        {
            Show(100);
            Table.FocusRows();

            Table.PressKey(SDL_Keycode.SDLK_DOWN);
            Table.PressKey(SDL_Keycode.SDLK_DOWN, Shift);
            Table.PressKey(SDL_Keycode.SDLK_DOWN, Shift);
            await Assert.That(Selection).IsEqualTo("2 3 4 | 4");
            Table.PressKey(SDL_Keycode.SDLK_HOME, Shift);
            await Assert.That(Selection).IsEqualTo("1 2 | 1");

            Table.PressKey(SDL_Keycode.SDLK_END, Ctrl);
            await Assert.That(Selection).IsEqualTo("1 2 | 100");
            Table.PressKey(SDL_Keycode.SDLK_SPACE, Ctrl);
            await Assert.That(Selection).IsEqualTo("1 2 100 | 100");

            // Space alone only adds the row, and Shift selects from there
            Table.PressKey(SDL_Keycode.SDLK_UP, Ctrl);
            Table.PressKey(SDL_Keycode.SDLK_SPACE);
            Table.PressKey(SDL_Keycode.SDLK_SPACE);
            await Assert.That(Selection).IsEqualTo("1 2 99 100 | 99");
            Table.PressKey(SDL_Keycode.SDLK_UP, Ctrl);
            Table.PressKey(SDL_Keycode.SDLK_UP, Ctrl);
            Table.PressKey(SDL_Keycode.SDLK_SPACE, Shift);
            await Assert.That(Selection).IsEqualTo("97 98 99 | 97");

            // Windows sends the text of Space also with Ctrl, which must not begin a search
            Input.PressKey(SDL_Keycode.SDLK_SPACE, Ctrl);
            Input.SendText(" ");
            Input.ReleaseKey(SDL_Keycode.SDLK_SPACE);
            Input.TypeText("3");
            Table.RunFrame();
            await Assert.That(Selection).IsEqualTo("3 | 3");

            Table.PressKey(SDL_Keycode.SDLK_A, Ctrl);
            await Assert.That(Table.Rows.GetSelectedItems()).Count().IsEqualTo(100);
        }

        [Test]
        public async Task OnlyOneRowIsSelectedWhereSeveralCannotBe()
        {
            using var table = new TestTable(WindowSize, [Number], selectsSeveral: false);
            table.Show([1, 2, 3, 4, 5]);
            table.FocusRows();

            // Enter has nothing to open, also with Shift
            table.PressKey(SDL_Keycode.SDLK_RETURN);
            table.PressKey(SDL_Keycode.SDLK_RETURN, Shift);
            await Assert.That(table.Rows.GetSelectedItems()).IsEmpty();

            table.PressKey(SDL_Keycode.SDLK_DOWN);
            table.PressKey(SDL_Keycode.SDLK_DOWN, Shift);
            await Assert.That(table.Rows.GetSelectedItems().Single()).IsEqualTo(3);

            // Ctrl+Space clears the selection, and the next one brings the focused row back
            table.PressKey(SDL_Keycode.SDLK_SPACE, Ctrl);
            await Assert.That(table.Rows.GetSelectedItems()).IsEmpty();
            table.PressKey(SDL_Keycode.SDLK_SPACE, Ctrl);
            await Assert.That(table.Rows.GetSelectedItems().Single()).IsEqualTo(3);

            // Shift changes nothing, also with Space
            table.PressKey(SDL_Keycode.SDLK_SPACE, Ctrl);
            table.PressKey(SDL_Keycode.SDLK_SPACE, Shift);
            await Assert.That(table.Rows.GetSelectedItems().Single()).IsEqualTo(3);

            var place = table.Entry.GetRows(0, 1).Single().Bounds!.Value;
            table.App.Input.Held = Shift;
            table.App.Input.Click(place.Location + place.Size / 2);
            table.RunFrame();
            await Assert.That(table.Rows.GetSelectedItems().Single()).IsEqualTo(1);
            await Assert.That(table.SelectedResults).IsEqualTo(7);
        }

        [Test]
        public async Task ArrowKeyWithoutANextRowKeepsTheSelection()
        {
            Show(3);
            Table.FocusRows();

            Table.PressKey(SDL_Keycode.SDLK_UP);
            await Assert.That(Selection).IsEqualTo(" | 1");
            Table.PressKey(SDL_Keycode.SDLK_UP, Shift);
            await Assert.That(Selection).IsEqualTo(" | 1");
            await Assert.That(Table.SelectedResults).IsEqualTo(0);

            Table.PressKey(SDL_Keycode.SDLK_PAGEUP);
            await Assert.That(Selection).IsEqualTo("1 | 1");

            Table.PressKey(SDL_Keycode.SDLK_END, Shift);
            Table.PressKey(SDL_Keycode.SDLK_DOWN);
            await Assert.That(Selection).IsEqualTo("1 2 3 | 3");
        }

        [Test]
        public async Task SelectionBelongsToTheItems()
        {
            Show(25);
            Click(1);
            Click(4, Ctrl);
            Click(3, Ctrl);
            Table.ClickHeader("Digit");
            Table.WaitForSort();
            await Assert.That(Selection).IsEqualTo("2 4 5 | 4");
            Table.PressKey(SDL_Keycode.SDLK_C, Ctrl);
            await Assert.That(Table.Platform.CopiedText).IsEqualTo($"2\t2{Environment.NewLine}4\t4{Environment.NewLine}5\t5");

            // Remove the focused row, which is one of the selected ones
            Table.Set([1, 2, 3, 5, 6]);
            await Assert.That(Selection).IsEqualTo("2 5 | 2");
            Show(25);
            await Assert.That(Selection).IsEqualTo(" | 10");
        }

        [Test]
        public async Task RectangleSelectsFromEmptySpaceAndScrolls()
        {
            Show(3);
            var below = GetRowMiddle(2) + new Size(0, GetRowMiddle(2).Y - GetRowMiddle(1).Y);

            Drag(below, GetRowMiddle(1));
            await Assert.That(Selection).IsEqualTo("2 3 | 2");
            Input.MoveTo(GetRowMiddle(2));
            Release();
            await Assert.That(Selection).IsEqualTo("3 | 3");

            // A drag from a row selects nothing, and a click on empty space clears the selection
            Drag(GetRowMiddle(0), GetRowMiddle(1));
            Release();
            await Assert.That(Selection).IsEqualTo("3 | 3");
            await Assert.That(Table.SelectedResults).IsEqualTo(1);
            Input.Click(below);
            Table.RunFrame();
            await Assert.That(Selection).IsEqualTo(" | 3");
            await Assert.That(Table.SelectedResults).IsEqualTo(2);

            // Beside narrow columns, a rectangle goes on beyond the visible rows
            Show(100);
            Control number = Table.App.Find("Number");
            DoubleClick(new Point(number.Place.Right, number.Place.Y + 1));
            var second = GetRowMiddle(1);
            Drag(second with { X = 300 }, new Point(50, WindowSize.Height + 50));

            for (var i = 0; i < 100; i++)
            {
                Table.RunFrame();
            }

            await Assert.That(Table.Rows.GetSelectedItems().SequenceEqual(Enumerable.Range(2, 99))).IsTrue();
        }

        [Test]
        public async Task RectangleEndsWithTheFocus()
        {
            Show(3);
            var below = GetRowMiddle(2) + new Size(0, GetRowMiddle(2).Y - GetRowMiddle(1).Y);

            Drag(below, GetRowMiddle(1));
            Table.App.OpenDialog();

            for (var i = 0; i < 4; i++)
            {
                Table.RunFrame();
            }

            Table.PressKey(SDL_Keycode.SDLK_ESCAPE);
            Release();
            await Assert.That(Selection).IsEqualTo("2 3 | 2");
            await Assert.That(Table.SelectedResults).IsEqualTo(1);

            // The release after Tab is no click on empty space
            Drag(below, GetRowMiddle(2));
            Table.PressKey(SDL_Keycode.SDLK_TAB);
            Input.MoveTo(below);
            Release();
            await Assert.That(Selection).IsEqualTo("3 | 3");
        }

        [Test]
        public async Task ColumnsKeepTheirWidthAndScrollTogether()
        {
            Show(30);
            Control number = Table.App.Find("Number");
            Control digit = Table.App.Find("Digit");
            var tableWidth = Table.Entry.Bounds.Width;
            await Assert.That(digit.Place.Left).IsEqualTo(number.Place.Right);

            // The other column gets wider, and is not hidden in a narrow table
            var edge = new Point(number.Place.Right, number.Place.Y + number.Place.Height / 2);
            var distance = number.Place.Width / 2;
            var digitWidth = digit.Place.Width + distance;
            Drag(edge, edge - new Size(distance, 0));
            Release();
            var narrowSize = WindowSize with { Width = digitWidth };
            Table.App.Window.RequestFrame(narrowSize, 1);
            Table.RunFrame();
            var width = number.Place.Width;
            await Assert.That(digit.Place.Width).IsEqualTo(digitWidth);

            Table.FocusRows();
            Table.PressKey(SDL_Keycode.SDLK_RIGHT);
            await Assert.That(number.Place.Left).IsLessThan(Table.Entry.Bounds.Left);
            await Assert.That(number.Place.Width).IsEqualTo(width);
            RepeatedFrame.AllocatesNothing(() => Table.Build(narrowSize));

            // The focused title scrolls into view
            Table.PressKey(SDL_Keycode.SDLK_TAB, Shift);
            Table.PressKey(SDL_Keycode.SDLK_END);
            await Assert.That(digit.Place.Right).IsLessThanOrEqualTo(Table.Entry.Bounds.Right);

            Table.App.Window.RequestFrame(WindowSize, 1);
            Table.RunFrame();
            DoubleClick(new Point(number.Place.Right, edge.Y));
            await Assert.That(digit.Place.Right).IsLessThan(tableWidth);
            await Assert.That(number.Place.Left).IsEqualTo(Table.Entry.Bounds.Left);
        }

        [Test]
        public async Task EscapeTakesBackTheWidthsOfADrag()
        {
            Show(3);
            Control number = Table.App.Find("Number");
            Control digit = Table.App.Find("Digit");
            var width = number.Place.Width;

            var edge = new Point(number.Place.Right, number.Place.Y + number.Place.Height / 2);
            Drag(edge, edge - new Size(10, 0));
            await Assert.That(number.Place.Width).IsEqualTo(width - 10);
            Table.PressKey(SDL_Keycode.SDLK_ESCAPE);
            await Assert.That(number.Place.Width).IsEqualTo(width);

            // A narrow table still hides columns then
            Table.App.Window.RequestFrame(new Size(120, 200), 1);
            Table.RunFrame();
            await Assert.That(digit.IsHidden).IsTrue();
        }
    }
}
