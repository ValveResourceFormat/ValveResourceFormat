using System.Drawing;
using SDL;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace Tests.Viewer
{
    /// <summary>Window with only a table of numbers, which is sorted by the first column.</summary>
    internal sealed class TestTable : IDisposable
    {
        private readonly TableColumn<int>[] Columns;

        private readonly bool IsForReading;

        private readonly bool SelectsSeveral;

        /// <summary>Time of the last frame.</summary>
        public TimeSpan Time { get; private set; } = TimeSpan.FromSeconds(100);

        public TestPlatform Platform { get; } = new();

        public TestApp App { get; }

        public TableRows<int> Rows { get; private set; }

        /// <summary>Number of results with <see cref="RowAction.Selected"/>.</summary>
        public int SelectedResults { get; private set; }

        /// <summary>All other results, each with the number of the row.</summary>
        public List<string> Results { get; } = [];

        public ControlEntry Entry => App.FindEntry("Table", Role.Table);

        /// <param name="size">Size of the window in pixels.</param>
        /// <param name="columns">Columns from left to right.</param>
        /// <param name="isForReading">Whether the table is for reading, with the focus on one cell.</param>
        /// <param name="selectsSeveral">Whether several rows can be selected.</param>
        public TestTable(Size size, TableColumn<int>[] columns, bool isForReading = false, bool selectsSeveral = true)
        {
            Columns = columns;
            IsForReading = isForReading;
            SelectsSeveral = selectsSeveral;
            App = new TestApp(Platform, size);
            Rows = CreateRows();

            App.App.Windows[0].BuildContent = ui =>
            {
                ui.NextIsMain();

                var result = ui.Table("Table", Rows);

                if (result.Action == RowAction.Selected)
                {
                    SelectedResults++;
                }
                else if (result.Action != RowAction.None)
                {
                    Results.Add($"{result.Action} {result.Item}");
                }
            };
        }

        public void Dispose() => App.Dispose();

        private TableRows<int> CreateRows() => new(App.App.Jobs, Columns, sortedBy: Columns[0], IsForReading, SelectsSeveral);

        /// <summary>Replaces <see cref="Rows"/> with new ones once they are sorted, as a view with several tables does.</summary>
        public void ShowNewRows(int[] items)
        {
            var rows = CreateRows();
            App.Post(() => rows.Show(items));
            RunFrame();
            App.RunUntil(() => rows.Sorted.IsCompleted);
            App.Post(() => Rows = rows);
            RunFrame();
        }

        /// <summary>Shows other rows, and waits for them.</summary>
        public void Show(int[] items)
        {
            App.Post(() => Rows.Show(items));
            WaitForSort();
        }

        /// <summary>Replaces the rows after a change of the same content, and waits for them.</summary>
        public void Set(int[] items)
        {
            App.Post(() => Rows.Set(items));
            WaitForSort();
        }

        public void WaitForSort()
        {
            RunFrame();
            App.RunUntil(() => Rows.Sorted.IsCompleted);
            RunFrame();
        }

        /// <summary>Runs a frame after all motions and typed texts.</summary>
        public void RunFrame()
        {
            Time += TimeSpan.FromSeconds(2);
            App.Input.Time = Time;
            App.RunFrame(Time);
        }

        public void PressKey(SDL_Keycode key, SDL_Keymod modifiers = SDL_Keymod.SDL_KMOD_NONE)
        {
            App.Input.Type(key, modifiers);
            RunFrame();
        }

        public void FocusRows()
        {
            App.Post(() => App.Content.Act(Entry, ControlAction.Focus));
            RunFrame();
        }

        public void ClickHeader(string title) => App.Input.Click(App.Find(title));

        /// <summary>Builds the content once more at the time of the last frame.</summary>
        public void Build(Size size) => App.Content.Build(size, 1, Time);
    }
}
