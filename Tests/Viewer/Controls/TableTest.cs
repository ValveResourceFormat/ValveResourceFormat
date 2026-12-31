using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using SDL;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace Tests.Viewer
{
    /// <summary>Tests of a table with a million rows, from the event of SDL to the rows that show.</summary>
    public sealed class TableTest : IDisposable
    {
        private const int RowCount = 1_000_000;

        private static readonly TableColumn<int> Number = new("Number", static (item, ref text) => text.AppendFormatted(item))
        {
            Comparison = static (first, second) => first.CompareTo(second),
        };

        /// <summary>Column with only three different texts.</summary>
        private static readonly TableColumn<int> Kind = new("Kind", static (item, ref text) => text.AppendFormatted(item % 3)) { UsualText = "0" };

        private readonly TestTable Table = new(new Size(300, 200), [Number, Kind]);

        /// <summary>Text of the selected row, whose place in the list is behind the colon.</summary>
        private string Selected => GetPlace(static row => row.IsSelected);

        private string Focused => GetPlace(static row => row.IsFocused);

        public TableTest()
        {
            Table.Set([.. Enumerable.Range(1, RowCount)]);
        }

        public void Dispose() => Table.Dispose();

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
            Table.App.Input.TypeText("500000");
            Table.RunFrame();
            await Assert.That(Selected).IsEqualTo("500000:499999");

            // The old rows stay until the end of the sort, and no frame waits
            Table.ClickHeader("Kind");
            Table.RunFrame();
            Table.RunFrame();
            await Assert.That(Table.Rows.Sorted.IsCompleted).IsFalse();
            await Assert.That(Table.Entry.GetRows(1, 1).Single().Text).IsEqualTo("2");

            Table.WaitForSort();
            await Assert.That(GetTexts(3)).IsEqualTo("3 6 9");
            await Assert.That(Selected).IsEqualTo("500000:833333");

            Table.ClickHeader("Kind");
            Table.WaitForSort();
            await Assert.That(GetTexts(3)).IsEqualTo("2 5 8");
            await Assert.That(Selected).IsEqualTo("500000:166666");

            Table.PressKey(SDL_Keycode.SDLK_DOWN);
            await Assert.That(Selected).IsEqualTo("500003:166667");
            await Assert.That(Table.Entry.GetRows(166667, 1).Single().Bounds).IsNotNull();
        }

        [Test]
        public async Task SortingKeepsSeveralSelectedRows()
        {
            Table.FocusRows();
            Table.PressKey(SDL_Keycode.SDLK_A, SDL_Keymod.SDL_KMOD_LCTRL);
            await Assert.That(Table.Rows.GetSelectedItems()).Count().IsEqualTo(RowCount);

            // A range of half the rows, without one and with another
            Table.PressKey(SDL_Keycode.SDLK_HOME);
            Table.App.Input.TypeText("500000");
            Table.RunFrame();
            Table.PressKey(SDL_Keycode.SDLK_HOME, SDL_Keymod.SDL_KMOD_LSHIFT);
            Table.PressKey(SDL_Keycode.SDLK_SPACE, SDL_Keymod.SDL_KMOD_LCTRL);
            Table.PressKey(SDL_Keycode.SDLK_END, SDL_Keymod.SDL_KMOD_LCTRL);
            Table.PressKey(SDL_Keycode.SDLK_SPACE, SDL_Keymod.SDL_KMOD_LCTRL);
            int[] expected = [.. Enumerable.Range(2, 499_999), RowCount];

            Table.ClickHeader("Kind");
            Table.RunFrame();
            await Assert.That(Table.Rows.Sorted.IsCompleted).IsFalse();
            Table.WaitForSort();
            var selected = Table.Rows.GetSelectedItems();
            await Assert.That(selected[0]).IsEqualTo(3);
            Array.Sort(selected);
            await Assert.That(selected.SequenceEqual(expected)).IsTrue();
            await Assert.That(Focused).IsEqualTo("1000000:666666");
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
            Table.WaitForSort();

            await Assert.That(GetTexts(10)).IsEqualTo("6 5 4 3 2 1");
            await Assert.That(Table.App.Find("Number").Value).IsEqualTo("descending");
            await Assert.That(Table.App.Find("Kind").Value).IsNull();
            await Assert.That((Selected, Focused)).IsEqualTo(("none", "4:2"));
        }

        [Test]
        public async Task HeaderIsOneStopWithKeysOfItsOwn()
        {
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
    }
}
