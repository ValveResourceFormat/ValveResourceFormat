using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using SDL;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace Tests.Viewer
{
    /// <summary>Tests of a table with a thousand rows, from the event of SDL to the rows that show.</summary>
    public sealed class TableTest : IDisposable
    {
        private const int RowCount = 1_000;

        private static readonly TableColumn<int> Number = new("Number", static (item, ref text) => text.AppendFormatted(item))
        {
            Comparison = static (first, second) => first.CompareTo(second),
        };

        /// <summary>Ends once the sort by <see cref="Kind"/> can go on.</summary>
        private readonly TaskCompletionSource KindSort = new();

        /// <summary>Column with only three different texts.</summary>
        private readonly TableColumn<int> Kind;

        private readonly TestTable Table;

        /// <summary>Text of the selected row, whose place in the list is behind the colon.</summary>
        private string Selected => GetPlace(static row => row.IsSelected);

        private string Focused => GetPlace(static row => row.IsFocused);

        public TableTest()
        {
            Kind = new("Kind", static (item, ref text) => text.AppendFormatted(item % 3))
            {
                UsualText = "0",
                GroupComparison = WaitForKindSort,
            };
            Table = new(new Size(300, 200), [Number, Kind]);
            Table.Set([.. Enumerable.Range(1, RowCount)]);
        }

        public void Dispose()
        {
            KindSort.TrySetResult();
            Table.Dispose();
        }

        private int WaitForKindSort(int first, int second)
        {
            // A limit, so that a frame that waits for the sort fails the test
            KindSort.Task.Wait(TimeSpan.FromSeconds(30));
            return 0;
        }

        private string GetPlace(Func<RowEntry, bool> isWanted)
        {
            var row = Table.Entry.GetRows(0, Table.Entry.Total).Find(row => isWanted(row));
            return row == null ? "none" : $"{row.Text}:{row.Index}";
        }

        private string GetTexts(int count) => string.Join(' ', Table.Entry.GetRows(0, count).Select(static row => row.Text));

        [Test]
        public async Task SortingKeepsTheSelectedRowAndTheOrderOfEqualRows()
        {
            Table.FocusRows();
            Table.App.Input.TypeText("500");
            Table.RunFrame();
            await Assert.That(Selected).IsEqualTo("500:499");

            // The old rows stay until the end of the sort, and no frame waits
            Table.ClickHeader("Kind");
            Table.RunFrame();
            Table.RunFrame();
            await Assert.That(Table.Rows.Sorted.IsCompleted).IsFalse();
            await Assert.That(Table.Entry.GetRows(1, 1).Single().Text).IsEqualTo("2");

            KindSort.SetResult();
            Table.WaitForSort();
            await Assert.That(GetTexts(3)).IsEqualTo("3 6 9");
            await Assert.That(Selected).IsEqualTo("500:833");

            Table.ClickHeader("Kind");
            Table.WaitForSort();
            await Assert.That(GetTexts(3)).IsEqualTo("2 5 8");
            await Assert.That(Selected).IsEqualTo("500:166");

            Table.PressKey(SDL_Keycode.SDLK_DOWN);
            await Assert.That(Selected).IsEqualTo("503:167");
            await Assert.That(Table.Entry.GetRows(167, 1).Single().Bounds).IsNotNull();
        }

        [Test]
        public async Task SortingKeepsSeveralSelectedRows()
        {
            Table.FocusRows();
            Table.PressKey(SDL_Keycode.SDLK_A, SDL_Keymod.SDL_KMOD_LCTRL);
            await Assert.That(Table.Rows.GetSelectedItems()).Count().IsEqualTo(RowCount);

            // A range of half the rows, without one and with another
            Table.PressKey(SDL_Keycode.SDLK_HOME);
            Table.App.Input.TypeText("500");
            Table.RunFrame();
            Table.PressKey(SDL_Keycode.SDLK_HOME, SDL_Keymod.SDL_KMOD_LSHIFT);
            Table.PressKey(SDL_Keycode.SDLK_SPACE, SDL_Keymod.SDL_KMOD_LCTRL);
            Table.PressKey(SDL_Keycode.SDLK_END, SDL_Keymod.SDL_KMOD_LCTRL);
            Table.PressKey(SDL_Keycode.SDLK_SPACE, SDL_Keymod.SDL_KMOD_LCTRL);
            int[] expected = [.. Enumerable.Range(2, 499), RowCount];

            Table.ClickHeader("Kind");
            Table.RunFrame();
            await Assert.That(Table.Rows.Sorted.IsCompleted).IsFalse();
            KindSort.SetResult();
            Table.WaitForSort();
            var selected = Table.Rows.GetSelectedItems();
            await Assert.That(selected[0]).IsEqualTo(3);
            Array.Sort(selected);
            await Assert.That(selected.SequenceEqual(expected)).IsTrue();
            await Assert.That(Focused).IsEqualTo("1000:666");
        }

        [Test]
        public async Task OnlyTheNewestRowsAndOrderShow()
        {
            Table.ClickHeader("Kind");
            Table.RunFrame();
            Table.App.Post(() => Table.Rows.Show([1, 2, 3, 4, 5, 6], focused: 4));
            Table.RunFrame();
            Table.ClickHeader("Number");
            Table.RunFrame();
            Table.ClickHeader("Number");
            KindSort.SetResult();
            Table.WaitForSort();

            await Assert.That(GetTexts(10)).IsEqualTo("6 5 4 3 2 1");
            await Assert.That(Table.App.Find("Number").Value).IsEqualTo("descending");
            await Assert.That(Table.App.Find("Kind").Value).IsNull();
            await Assert.That((Selected, Focused)).IsEqualTo(("none", "4:2"));
        }

        [Test]
        public async Task HeaderIsOneStopWithKeysOfItsOwn()
        {
            KindSort.SetResult();
            Table.Show([1, 2, 3, 4]);
            Table.FocusRows();
            Table.PressKey(SDL_Keycode.SDLK_TAB, SDL_Keymod.SDL_KMOD_LSHIFT);
            Table.PressKey(SDL_Keycode.SDLK_RIGHT);
            Table.PressKey(SDL_Keycode.SDLK_RETURN);
            Table.WaitForSort();
            await Assert.That(Table.App.Find("Kind").Value).IsEqualTo("ascending");
            await Assert.That(Table.App.FindEntry("Table", Role.Group).IsFocused).IsTrue();

            Table.PressKey(SDL_Keycode.SDLK_TAB);
            await Assert.That(Table.Entry.IsFocused).IsTrue();

            // A click on a title gives the focus to the rows
            Table.PressKey(SDL_Keycode.SDLK_TAB, SDL_Keymod.SDL_KMOD_LSHIFT);
            Table.ClickHeader("Number");
            Table.WaitForSort();
            await Assert.That(Table.Entry.IsFocused).IsTrue();
        }

        [Test]
        public async Task FocusOfTheHeaderLeavesOutAColumnThatIsGone()
        {
            var middle = new TableColumn<int>("Middle", static (item, ref text) => text.AppendFormatted(item)) { UsualText = "0" };
            var last = new TableColumn<int>("Last", static (item, ref text) => text.AppendFormatted(item));
            using var table = new TestTable(new Size(600, 200), [Number, middle, last]);
            table.Show([1, 2, 3]);

            var header = table.App.FindEntry("Table", Role.Group).Control;
            var first = table.App.Find("Number");
            var start = first.Place.Right;

            DragTo(0);
            table.FocusRows();
            table.PressKey(SDL_Keycode.SDLK_TAB, SDL_Keymod.SDL_KMOD_LSHIFT);
            await Assert.That(header.FocusedPart.Name).IsEqualTo("Middle");

            DragTo(start);
            await Assert.That(header.FocusedPart.Name).IsEqualTo("Number");

            DragTo(600);
            await Assert.That(table.App.Find("Middle").Place.Width).IsEqualTo(0);
            table.PressKey(SDL_Keycode.SDLK_RIGHT);
            await Assert.That(header.FocusedPart.Name).IsEqualTo("Last");

            void DragTo(int x)
            {
                table.App.Input.MoveTo(new Point(first.Place.Right, first.Place.Y + 5));
                table.App.Input.Press();
                table.App.Input.MoveTo(new Point(x, first.Place.Y + 5));
                table.App.Input.Release();
                table.RunFrame();
            }
        }

        [Test]
        public async Task WheelOverTheHeaderScrollsTheRows()
        {
            Table.App.Input.MoveTo(Table.App.Find("Number"));
            Table.App.Input.TurnWheel(-3);
            Table.RunFrame();
            Table.RunFrame();
            await Assert.That(Table.Entry.GetRows(0, 1).Single().Bounds).IsNull();
        }

        [Test]
        public async Task DraggedColumnKeepsItsWidthAndComesBackFromNothing()
        {
            var size = new Size(600, 200);
            var last = new TableColumn<int>("Last", static (item, ref text) => text.AppendFormatted(item));
            using var table = new TestTable(size, [Number, last]);
            table.Show([1, 2, 3]);

            var first = table.App.Find("Number");
            var end = table.App.Find("Last");
            var endRight = end.Place.Right;

            await DragTo(200);
            table.Build(size with { Width = 700 });
            await Assert.That((first.Place.Width, end.Place.Right)).IsEqualTo((200, endRight + 100));
            table.Build(size);

            // Each column goes away and can be dragged out again at the same place
            await DragTo(0);
            await DragTo(300);
            await DragTo(endRight);
            await DragTo(250);
            await DragTo(endRight - 2);
            await DragTo(250);

            async Task DragTo(int x)
            {
                table.App.Input.MoveTo(new Point(first.Place.Right, first.Place.Y + 5));
                table.App.Input.Press();
                table.App.Input.MoveTo(new Point(x, first.Place.Y + 5));
                table.App.Input.Release();
                table.RunFrame();
                await Assert.That((first.Place.Width, end.Place.Right)).IsEqualTo((x, endRight));
            }
        }

        [Test]
        public async Task GrowingColumnKeepsItsSmallestWidthAfterDrags()
        {
            var size = new Size(600, 200);
            var narrowSize = new Size(50, 200);
            var last = new TableColumn<int>("Last", static (item, ref text) => text.AppendFormatted(item));
            using var table = new TestTable(size, [Number, last]);
            table.Show([1, 2, 3]);

            var first = table.App.Find("Number");
            var end = table.App.Find("Last");
            table.Build(narrowSize);
            var smallestWidth = end.Place.Width;

            await CheckAfterDragTo(400);
            await CheckAfterDragTo(100);

            // A column that a drag has hidden comes back with another drag or a double click
            DragTo(600);
            await CheckAfterDragTo(300);
            DragTo(600);
            table.App.Input.Click(GetEdge());
            table.App.Input.Click(GetEdge());
            table.RunFrame();
            await CheckSmallestWidth();

            Point GetEdge() => new(first.Place.Right, first.Place.Y + 5);

            void DragTo(int x)
            {
                table.Build(size);
                table.App.Input.MoveTo(GetEdge());
                table.App.Input.Press();
                table.App.Input.MoveTo(new Point(x, first.Place.Y + 5));
                table.App.Input.Release();
                table.RunFrame();
            }

            Task CheckAfterDragTo(int x)
            {
                DragTo(x);
                return CheckSmallestWidth();
            }

            async Task CheckSmallestWidth()
            {
                table.Build(narrowSize);
                await Assert.That(end.Place.Width).IsEqualTo(smallestWidth);
            }
        }

        [Test]
        public async Task GrowingColumnsShareTheFreeWidthAfterDragOfAnother()
        {
            var size = new Size(700, 200);
            var usual = new TableColumn<int>("Usual", static (item, ref text) => text.AppendFormatted(item)) { UsualText = "0" };
            var last = new TableColumn<int>("Last", static (item, ref text) => text.AppendFormatted(item));
            using var table = new TestTable(size, [Number, Kind, usual, last]);
            table.Show([1, 2, 3]);

            var held = table.App.FindEntry("Kind", Role.Separator).Control.Place.Location;
            table.App.Input.MoveTo(held);
            table.App.Input.Press();
            table.App.Input.MoveTo(held with { X = held.X + 20 });
            table.App.Input.Release();
            table.RunFrame();
            table.Build(size with { Width = 900 });

            var difference = table.App.Find("Number").Place.Width - table.App.Find("Last").Place.Width;
            await Assert.That(Math.Abs(difference)).IsLessThanOrEqualTo(1);
        }

        [Test]
        public async Task DragMovesOnlyTheHeldEdgeAndKeepsTheTableFilled()
        {
            var size = new Size(600, 200);
            var last = new TableColumn<int>("Last", static (item, ref text) => text.AppendFormatted(item));
            using var table = new TestTable(size, [Number, Kind, last]);
            table.Show([1, 2, 3]);

            var first = table.App.Find("Number");
            var held = table.App.FindEntry("Kind", Role.Separator).Control;
            var end = table.App.Find("Last");
            var firstRight = first.Place.Right;
            var heldAt = held.Place.Location;
            var endRight = end.Place.Right;
            var distance = end.Place.Width / 4;

            table.App.Input.MoveTo(heldAt);
            table.App.Input.Press();

            foreach (var x in (int[])[heldAt.X + distance, heldAt.X - distance / 4, heldAt.X + distance / 2])
            {
                table.App.Input.MoveTo(new Point(x, heldAt.Y));
                table.RunFrame();
                await Assert.That((first.Place.Right, held.Place.X, end.Place.Right)).IsEqualTo((firstRight, x, endRight));
            }

            table.App.Input.Release();
            table.RunFrame();

            // The columns still fill a wider and a narrower window
            foreach (var change in (int[])[distance, -distance])
            {
                table.Build(size with { Width = size.Width + change });
                await Assert.That(end.Place.Right).IsEqualTo(endRight + change);
            }
        }
    }
}
