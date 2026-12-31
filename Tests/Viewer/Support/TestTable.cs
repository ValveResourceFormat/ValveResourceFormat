using System.Drawing;
using SDL;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace Tests.Viewer
{
    /// <summary>Window with only a table of numbers, which is sorted by the first column.</summary>
    internal sealed class TestTable : IDisposable
    {
        /// <summary>Time of the last frame.</summary>
        private TimeSpan Time = TimeSpan.FromSeconds(100);

        public TestPlatform Platform { get; } = new();

        public TestApp App { get; }

        public TableRows<int> Rows { get; }

        /// <summary>Number of results with <see cref="RowAction.Selected"/>.</summary>
        public int SelectedResults { get; private set; }

        public ControlEntry Entry => App.FindEntry("Table", Role.Table);

        /// <param name="size">Size of the window in pixels.</param>
        /// <param name="columns">Columns from left to right.</param>
        public TestTable(Size size, TableColumn<int>[] columns)
        {
            App = new TestApp(Platform, size);
            Rows = new TableRows<int>(App.App.Jobs, columns, sortedBy: columns[0]);

            App.App.Windows[0].BuildContent = ui =>
            {
                ui.NextIsMain();

                if (ui.Table("Table", Rows).Action == RowAction.Selected)
                {
                    SelectedResults++;
                }
            };
        }

        public void Dispose() => App.Dispose();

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
