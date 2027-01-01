using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using SDL;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace Tests.Viewer
{
    /// <summary>Tests of the lines in a grid, and of the place that a grid shares with a table.</summary>
    public sealed class GridTest : IDisposable
    {
        private const SDL_Keymod Ctrl = SDL_Keymod.SDL_KMOD_LCTRL;
        private const SDL_Keymod Shift = SDL_Keymod.SDL_KMOD_LSHIFT;

        /// <summary>Size for 4 items in a line, and 3 lines.</summary>
        private static readonly Size WindowSize = new(480, 300);

        private static readonly TableColumn<int> Number = new("Number", static (item, ref text) => text.AppendFormatted(item))
        {
            Comparison = static (first, second) => first.CompareTo(second),
        };

        private readonly TestTable Table = new(WindowSize, [Number]);

        private const int FirstIconSize = 32;

        private int IconSize = FirstIconSize;

        private bool ShowsTable;

        private int ZoomSteps;

        private ControlEntry Grid => Table.App.FindEntry("Grid", ShowsTable ? Role.Table : Role.ListBox);

        private string Selection => $"{string.Join(' ', Table.Rows.GetSelectedItems())} | {Table.Rows.Focused}";

        public GridTest()
        {
            Table.App.App.Windows[0].BuildContent = ui =>
            {
                ui.NextIsMain();

                if (ShowsTable)
                {
                    ui.Table("Grid", Table.Rows);
                    return;
                }

                ui.Grid("Grid", Table.Rows, IconSize, out var zoomSteps);
                ZoomSteps += zoomSteps;
            };
        }

        public void Dispose() => Table.Dispose();

        /// <summary>Shows numbers from 0 on, so that each item is equal to its index.</summary>
        private void Show(int count)
        {
            Table.Show([.. Enumerable.Range(0, count)]);
            Act(ControlAction.Focus);
        }

        private void Act(ControlAction action, int? row = null)
        {
            Table.App.Post(() => Table.App.Content.Act(Grid, action, row: row));
            Table.RunFrame();
        }

        private Rectangle GetPlace(int row) => Grid.GetRows(row, 1)[0].Bounds!.Value;

        [Test]
        [Arguments(0, SDL_Keycode.SDLK_LEFT, 0)]
        [Arguments(3, SDL_Keycode.SDLK_RIGHT, 4)]
        [Arguments(4, SDL_Keycode.SDLK_LEFT, 3)]
        [Arguments(9, SDL_Keycode.SDLK_RIGHT, 9)]
        [Arguments(2, SDL_Keycode.SDLK_UP, 2)]
        [Arguments(1, SDL_Keycode.SDLK_DOWN, 5)]
        [Arguments(7, SDL_Keycode.SDLK_DOWN, 9)]
        [Arguments(8, SDL_Keycode.SDLK_DOWN, 8)]
        [Arguments(9, SDL_Keycode.SDLK_UP, 5)]
        [Arguments(1, SDL_Keycode.SDLK_PAGEDOWN, 9)]
        [Arguments(3, SDL_Keycode.SDLK_PAGEDOWN, 9)]
        [Arguments(9, SDL_Keycode.SDLK_PAGEUP, 1)]
        public async Task KeysStayInLinesAndColumns(int start, SDL_Keycode key, int expected)
        {
            Show(10);
            await Assert.That(Grid.ItemsPerLine).IsEqualTo(4);
            Act(ControlAction.Select, start);
            Table.PressKey(key);
            await Assert.That(Selection).IsEqualTo($"{expected} | {expected}");

            // In reading order, as in a list
            Act(ControlAction.Select, start);
            Table.PressKey(key, Shift);
            var first = Math.Min(start, expected);
            var range = string.Join(' ', Enumerable.Range(first, Math.Abs(expected - start) + 1));
            await Assert.That(Selection).IsEqualTo($"{range} | {expected}");
        }

        [Test]
        public async Task CtrlAndSideKeysMoveTheFocusAlone()
        {
            Show(10);
            Act(ControlAction.Select, 3);
            Table.PressKey(SDL_Keycode.SDLK_RIGHT, Ctrl);
            await Assert.That(Selection).IsEqualTo("3 | 4");
        }

        /// <summary>Drags from the gap at the right of an item into another item.</summary>
        [Test]
        [Arguments(0, 6, "1 2 5 6 | 6")]
        [Arguments(6, 0, "0 1 2 4 5 6 | 0")]
        [Arguments(1, 11, "2 3 6 7 | 7")]
        [Arguments(0, 11, "1 2 3 5 6 7 9 | 9")]
        [Arguments(1, 1, "1 | 1")]
        public async Task RectangleSelectsABlock(int from, int to, string expected)
        {
            Show(10);
            Act(ControlAction.Select, 4);

            var first = GetPlace(0);
            var next = GetPlace(5);
            var start = new Point(GetPlace(from).Right + 1, GetPlace(from).Y + 5);
            var end = new Point(first.X + 5 + to % 4 * (next.X - first.X), first.Y + 10 + to / 4 * (next.Y - first.Y));

            Table.App.Input.MoveTo(start);
            Table.App.Input.Press();
            Table.App.Input.MoveTo(end);
            Table.RunFrame();
            await Assert.That(Selection).IsEqualTo(expected);

            Table.App.Input.Release();
            Table.RunFrame();
            await Assert.That(Selection).IsEqualTo(expected);

            // A click on the gap selects none
            Table.App.Input.Click(start);
            Table.RunFrame();
            await Assert.That(Table.Rows.SelectedCount).IsEqualTo(0);
        }

        /// <summary>Changes the form, the size of the icons and the width, in turns.</summary>
        [Test]
        [Arguments(90)]
        [Arguments(197)]
        public async Task FirstItemStaysWithEachSizeAndForm(int top)
        {
            Show(200);

            ScrollToTop(top);
            var first = GetFirstShown();

            for (var i = 0; i < 40; i++)
            {
                Change(showsTable: i % 5 == 4, iconSize: 16 + i * 37 % 200, width: 150 + i * 71 % 900);

                var shown = GetFirstShown();
                var isAtEnd = Grid.ScrollPosition == Grid.ScrollRange;
                var isInLine = shown <= first && first < shown + Math.Max(Grid.ItemsPerLine, 1);
                await Assert.That(isInLine || isAtEnd).IsTrue();
            }

            Change(showsTable: false, FirstIconSize, WindowSize.Width);
            await Assert.That(GetFirstShown()).IsEqualTo(first);
        }

        [Test]
        public async Task FirstItemStaysWithEachHeight()
        {
            Show(200);
            ScrollToTop(190);
            var first = GetFirstShown();

            foreach (var height in new[] { 900, 700, WindowSize.Height })
            {
                Change(showsTable: false, FirstIconSize, WindowSize.Width, height);
            }

            await Assert.That(GetFirstShown()).IsEqualTo(first);
        }

        [Test]
        [Arguments(true)]
        [Arguments(false)]
        public async Task EarlierPlaceComesBackFromTheEndOfOtherItems(bool showsTable)
        {
            Change(showsTable, FirstIconSize, WindowSize.Width);
            Show(500);
            ScrollToTop(300);
            var place = Table.Rows.Place;

            Show(200);
            Act(ControlAction.ScrollIntoView, 199);
            Change(showsTable, FirstIconSize, WindowSize.Width, height: 900);
            Table.App.Post(() => Table.Rows.Show([.. Enumerable.Range(0, 500)], place: place));
            Table.WaitForSort();
            await Assert.That(GetFirstShown()).IsEqualTo(300);
        }

        [Test]
        public async Task NewItemsLeaveTheStartInView()
        {
            Show(30);
            Act(ControlAction.Select, 29);
            Change(showsTable: false, iconSize: 24, width: 900, height: 900);
            await Assert.That(GetFirstShown()).IsEqualTo(0);

            Table.App.Post(() => Table.Rows.Set([.. Enumerable.Range(-100, 300)], RowScrolling.None));
            Table.WaitForSort();
            await Assert.That(100 - GetFirstShown()).IsBetween(0, Grid.ItemsPerLine - 1);
        }

        /// <summary>Scrolls a row to the top, from the end.</summary>
        private void ScrollToTop(int row)
        {
            Act(ControlAction.ScrollIntoView, Table.Rows.ItemCount - 1);
            Act(ControlAction.ScrollIntoView, row);
        }

        [Test]
        public async Task OnlyCtrlAndTheWheelZoom()
        {
            Show(200);
            Table.App.Input.MoveTo(Grid.Control);
            Table.App.Input.Held = Ctrl;
            Table.App.Input.TurnWheel(-2);
            Table.App.Input.TurnWheel(-0.5f);
            Table.RunFrame();
            await Assert.That(ZoomSteps).IsEqualTo(-2);
            Table.App.Input.TurnWheel(-0.5f);
            Table.RunFrame();
            await Assert.That(ZoomSteps).IsEqualTo(-3);
            await Assert.That(Grid.ScrollPosition).IsEqualTo(0);

            Table.App.Input.Held = SDL_Keymod.SDL_KMOD_NONE;
            Table.App.Input.TurnWheel(-1);
            Table.RunFrame();
            await Assert.That(ZoomSteps).IsEqualTo(-3);
            await Assert.That(Grid.ScrollPosition).IsGreaterThan(0);
        }

        private void Change(bool showsTable, int iconSize, int width, int height = 300)
        {
            ShowsTable = showsTable;
            IconSize = iconSize;
            Table.App.Window.RequestFrame(new Size(width, height), 1);
            Table.RunFrame();
        }

        private int GetFirstShown() => Grid.GetRows(0, Grid.Total).First(static row => row.Bounds != null).Index;
    }
}
