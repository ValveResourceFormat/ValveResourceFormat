using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using SDL;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace Tests.Viewer
{
    /// <summary>Tests of a table for reading, where the focus is on one cell.</summary>
    public sealed class ReadingTableTest : IDisposable
    {
        private const SDL_Keymod Ctrl = SDL_Keymod.SDL_KMOD_LCTRL;
        private const SDL_Keymod Shift = SDL_Keymod.SDL_KMOD_LSHIFT;

        private static readonly TableColumn<int>[] Columns =
        [
            new("First", static (item, ref text) => text.AppendFormatted(item))
            {
                Comparison = static (first, second) => first.CompareTo(second),
            },
            new("Second", static (item, ref text) =>
            {
                text.AppendLiteral("a\nb");
                text.AppendFormatted(item);
            }),
            new("Third", static (item, ref text) => text.AppendFormatted(-item)),
        ];

        private readonly TestTable Table = new(new Size(600, 200), Columns, isForReading: true);

        private string Selection => string.Join(' ', Table.Rows.GetSelectedItems());

        private string? CopiedText => Table.Platform.CopiedText;

        public ReadingTableTest()
        {
            ShowNewRows(3);
        }

        public void Dispose() => Table.Dispose();

        /// <summary>Replaces the rows with others, numbered from 1 on.</summary>
        private void ShowNewRows(int count) => Table.ShowNewRows([.. Enumerable.Range(1, count)]);

        private Rectangle GetPlace(int row) => Table.Entry.GetRows(row, 1).Single().Bounds!.Value;

        /// <summary>Gets the middle of the cell in the second column.</summary>
        private Point GetCell(int row)
        {
            var place = GetPlace(row);
            return place.Location + place.Size / 2;
        }

        private void Click(Point position, SDLButton button = SDLButton.SDL_BUTTON_LEFT)
        {
            Table.App.Input.Click(position, button);
            Table.RunFrame();
        }

        [Test]
        public async Task CopiesTheFocusedCellOrAllSelectedRows()
        {
            await Assert.That(Selection).IsEqualTo("1");

            Click(GetCell(1));
            Table.PressKey(SDL_Keycode.SDLK_C, Ctrl);
            await Assert.That(CopiedText).IsEqualTo("a\nb2");

            // Another row keeps the column, and the ends stop the focus
            Table.PressKey(SDL_Keycode.SDLK_UP);
            Table.PressKey(SDL_Keycode.SDLK_RIGHT);
            Table.PressKey(SDL_Keycode.SDLK_RIGHT);
            Table.PressKey(SDL_Keycode.SDLK_INSERT, Ctrl);
            await Assert.That(CopiedText).IsEqualTo("-1");
            Table.PressKey(SDL_Keycode.SDLK_LEFT, Ctrl);
            Table.PressKey(SDL_Keycode.SDLK_LEFT);
            Table.PressKey(SDL_Keycode.SDLK_C, Ctrl);
            await Assert.That(CopiedText).IsEqualTo("1");

            Table.PressKey(SDL_Keycode.SDLK_DOWN, Shift);
            Table.PressKey(SDL_Keycode.SDLK_C, Ctrl);
            var rows = $"1\ta\nb1\t-1{Environment.NewLine}2\ta\nb2\t-2";
            await Assert.That(CopiedText).IsEqualTo(rows);

            // Enter keeps the selected rows
            Table.PressKey(SDL_Keycode.SDLK_RETURN);
            await Assert.That(Selection).IsEqualTo("1 2");

            // The menu copies whole rows, also only one
            Table.PressKey(SDL_Keycode.SDLK_F10, Shift);
            Table.PressKey(SDL_Keycode.SDLK_RETURN);
            await Assert.That(CopiedText).IsEqualTo(rows);
            Click(GetCell(2), SDLButton.SDL_BUTTON_RIGHT);
            Table.App.Input.Click(Table.App.Find("Copy row"));
            Table.RunFrame();
            await Assert.That(CopiedText).IsEqualTo("3\ta\nb3\t-3");
        }

        [Test]
        public async Task NothingOfTheOldRowsActsOnNewOnes()
        {
            var input = Table.App.Input;
            var below = new Point(GetCell(0).X, GetPlace(2).Bottom + GetPlace(2).Height / 2);

            // A rectangle that is still dragged
            input.MoveTo(below);
            input.Press();
            input.MoveTo(GetCell(1));
            Table.RunFrame();
            await Assert.That(Selection).IsEqualTo("2 3");
            ShowNewRows(3);
            input.MoveTo(GetCell(2));
            input.Release();
            Table.RunFrame();
            await Assert.That(Selection).IsEqualTo("1");

            // A press on empty space, whose release would clear the selection
            input.MoveTo(below);
            input.Press();
            Table.RunFrame();
            ShowNewRows(3);
            input.Release();
            Table.RunFrame();
            await Assert.That(Selection).IsEqualTo("1");

            // An open menu
            Click(GetCell(1), SDLButton.SDL_BUTTON_RIGHT);
            input.MoveTo(Table.App.Find("Copy row"));
            ShowNewRows(100);
            await Assert.That(Table.App.Content.Describe().Exists(static entry => entry.Role == Role.MenuItem)).IsFalse();
            await Assert.That(Table.Entry.IsFocused).IsTrue();

            // The wheel, whose motion has not ended
            input.MoveTo(GetCell(1));
            input.TurnWheel(-3);
            Table.App.RunFrame(Table.Time);
            Table.App.RunFrame(Table.Time + TimeSpan.FromMilliseconds(20));
            ShowNewRows(100);
            await Assert.That(Table.Entry.GetRows(0, 1).Single().Bounds).IsNotNull();
            await Assert.That(Selection).IsEqualTo("1");
        }
    }
}
