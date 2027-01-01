using System.Drawing;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using SDL;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace Tests.Viewer
{
    /// <summary>Tests of a tree with a million rows, from the event of SDL to the result for the view.</summary>
    public sealed class TreeTest : IDisposable
    {
        private const int RowCount = 1_000_000;

        /// <summary>Root 0 with a million items, of which every tenth has ten children with negative numbers.</summary>
        private sealed class NumberTree : TreeRows<int>
        {
            private static readonly int[] Numbers = [.. Enumerable.Range(1, RowCount)];

            public NumberTree()
            {
                SetRoot(0);
            }

            protected override bool HasChildren(int item) => item >= 0 && item % 10 == 0;

            protected override ReadOnlySpan<int> GetChildren(int item)
                => item == 0 ? Numbers : Enumerable.Range(0, 10).Select(i => -item * 10 - i).ToArray();

            protected override void AppendItemText(int item, ref DefaultInterpolatedStringHandler text)
            {
                text.AppendLiteral("Row ");
                text.AppendFormatted(item);
            }

            protected override Icon GetItemIcon(int item) => AppIcons.Icons["File"];
        }

        private readonly TestPlatform Platform = new();
        private readonly TestApp TestApp;
        private readonly NumberTree Tree = new();

        /// <summary>Results that the view got.</summary>
        private readonly List<string> Results = [];

        private TimeSpan Time = TimeSpan.FromSeconds(100);

        private TestInput Input => TestApp.Input;

        private ControlEntry Entry => TestApp.Content.Describe().Find(static control => control.Role == Role.Tree)!;

        private string Selected => Entry.Value!;

        public TreeTest()
        {
            TestApp = new TestApp(Platform, new Size(300, 200));
            TestApp.App.Windows[0].BuildContent = ui =>
            {
                ui.NextIsMain();
                var result = ui.Tree("Tree", Tree);

                if (result.Action != RowAction.None)
                {
                    Results.Add($"{result.Action} {result.Item}");
                }
            };
            RunFrame();
        }

        public void Dispose() => TestApp.Dispose();

        private void RunFrame()
        {
            Input.Time = Time;
            TestApp.RunFrame(Time);
        }

        /// <summary>Ends all transitions, double clicks and typed texts.</summary>
        private void Wait()
        {
            RunFrame();
            Time += TimeSpan.FromSeconds(2);
            RunFrame();
        }

        private void PressKey(SDL_Keycode key)
        {
            Input.Type(key);
            Wait();
        }

        private RowEntry GetRow(int row) => Entry.GetRows(row, 1).Single();

        private void MoveToText(int row)
        {
            var place = GetRow(row).Bounds!.Value;
            Input.MoveTo(new Point(place.X + place.Width / 2, place.Y + place.Height / 2));
        }

        /// <summary>Moves the pointer onto the arrow of a row right below the root.</summary>
        private void MoveToArrow(int row)
        {
            var place = GetRow(row).Bounds!.Value;
            Input.MoveTo(new Point(place.X + place.Height / 2, place.Y + place.Height / 2));
        }

        private void Click()
        {
            Input.Press();
            Input.Release();
        }

        [Test]
        public async Task KeysMoveTheSelectionAndKeepItInView()
        {
            PressKey(SDL_Keycode.SDLK_TAB);
            PressKey(SDL_Keycode.SDLK_END);
            await Assert.That(Selected).IsEqualTo("Row 1000000");
            await Assert.That(GetRow(RowCount).Bounds!.Value.Height).IsEqualTo(GetRow(RowCount - 1).Bounds!.Value.Height);

            // The new rows are below the edge
            PressKey(SDL_Keycode.SDLK_RIGHT);
            await Assert.That(Entry.Total).IsEqualTo(RowCount + 11);
            PressKey(SDL_Keycode.SDLK_END);
            await Assert.That(Selected).IsEqualTo("Row -10000009");
            await Assert.That(GetRow(RowCount + 10).Bounds).IsNotNull();

            PressKey(SDL_Keycode.SDLK_LEFT);
            PressKey(SDL_Keycode.SDLK_LEFT);
            await Assert.That(Selected).IsEqualTo("Row 1000000");
            await Assert.That(Entry.Total).IsEqualTo(RowCount + 1);

            Input.TypeText("ROW 5000");
            Wait();
            await Assert.That(Selected).IsEqualTo("Row 5000");
            await Assert.That(GetRow(5000).Bounds).IsNotNull();

            // The same letter goes on to the next row
            Input.TypeText("rr");
            Wait();
            await Assert.That(Selected).IsEqualTo("Row 5002");

            PressKey(SDL_Keycode.SDLK_BACKSPACE);
            await Assert.That(Selected).IsEqualTo("Row 0");
            await Assert.That(Entry.ScrollPosition).IsEqualTo(0);

            Input.Type(SDL_Keycode.SDLK_DOWN, SDL_Keymod.SDL_KMOD_LCTRL);
            Wait();
            await Assert.That(Entry.ScrollPosition).IsEqualTo(GetRow(1).Bounds!.Value.Height);
            await Assert.That(Selected).IsEqualTo("Row 0");
        }

        [Test]
        public async Task OnlySignsOfTheNumberPadFold()
        {
            PressKey(SDL_Keycode.SDLK_TAB);

            Input.TypeText("-");
            RunFrame();
            await Assert.That(Entry.Total).IsEqualTo(RowCount + 1);
            Wait();

            Input.TypeNumberPadSign('-');
            RunFrame();
            await Assert.That(Entry.Total).IsEqualTo(1);

            // The name follows without a pause, so the text of the sign must not begin it
            Input.TypeNumberPadSign('+');
            Input.TypeText("row 10");
            RunFrame();
            await Assert.That(Selected).IsEqualTo("Row 10");

            Input.TypeText("+");
            RunFrame();
            await Assert.That(Entry.Total).IsEqualTo(RowCount + 1);

            Input.TypeNumberPadSign('+');
            RunFrame();
            await Assert.That(Entry.Total).IsEqualTo(RowCount + 11);
        }

        [Test]
        public async Task HeldKeyReportsOnlyTheLastRow()
        {
            PressKey(SDL_Keycode.SDLK_TAB);

            for (var i = 0; i < 20; i++)
            {
                Input.PressKey(SDL_Keycode.SDLK_DOWN, isRepeat: i > 0);
                RunFrame();
            }

            await Assert.That(Results).IsEmpty();
            await Assert.That(GetRow(20).Bounds).IsNotNull();

            Input.ReleaseKey(SDL_Keycode.SDLK_DOWN);
            RunFrame();
            await Assert.That(string.Join(", ", Results)).IsEqualTo("Selected 20");
        }

        [Test]
        public async Task ClosingARowKeepsWhatIsOpenInsideAndTakesTheSelection()
        {
            PressKey(SDL_Keycode.SDLK_TAB);
            Input.TypeText("row 10");
            Wait();
            PressKey(SDL_Keycode.SDLK_RIGHT);
            PressKey(SDL_Keycode.SDLK_HOME);
            var openCount = Entry.Total;

            PressKey(SDL_Keycode.SDLK_LEFT);
            await Assert.That(Entry.Total).IsEqualTo(1);

            PressKey(SDL_Keycode.SDLK_RIGHT);
            await Assert.That(Entry.Total).IsEqualTo(openCount);

            PressKey(SDL_Keycode.SDLK_END);
            Results.Clear();
            Tree.Collapse(0);
            Wait();
            await Assert.That(Selected).IsEqualTo("Row 0");
            await Assert.That(Results).IsEmpty();
        }

        [Test]
        public async Task MouseFoldsByTheArrowAndByADoubleClick()
        {
            TestApp.Content.Act(Entry, ControlAction.ScrollIntoView, row: 14);
            Wait();
            MoveToArrow(10);
            Click();
            Wait();
            await Assert.That(GetRow(10).IsExpanded).IsTrue();
            await Assert.That(Results).IsEmpty();

            MoveToText(10);
            Click();
            Click();
            Wait();
            await Assert.That(GetRow(10).IsExpanded).IsFalse();
            await Assert.That(string.Join(", ", Results)).IsEqualTo("Selected 10");

            // Without a paint in between, a click goes to the row that the screen still shows
            var row = GetRow(11).Bounds!.Value;
            MoveToArrow(10);
            Click();
            Input.MoveTo(new Point(row.Right - 20, row.Y + 5));
            Click();
            Wait();
            await Assert.That(Selected).IsEqualTo("Row 11");
        }

        [Test]
        public async Task OpeningARowAtTheLowerEdgeLeavesTheListInPlace()
        {
            TestApp.Content.Act(Entry, ControlAction.ScrollIntoView, row: 20);
            Wait();
            var position = Entry.ScrollPosition;
            MoveToArrow(20);
            Click();
            Wait();

            await Assert.That(GetRow(20).IsExpanded).IsTrue();
            await Assert.That(Entry.ScrollPosition).IsEqualTo(position);
        }

        /// <summary>Turns on transitions, and runs a frame soon after the start of one that opens or closes a row.</summary>
        private void StartFolding(int row, ControlAction action)
        {
            Platform.InputSettings = Platform.InputSettings with { RunsTransitions = true };
            TestApp.Content.Act(Entry, action, row: row);
            RunFrame();
            Time += Transition.Length / 10;
            RunFrame();
        }

        [Test]
        public async Task RowsChangeAtOnceAndAClickTakesTheRowThatShows()
        {
            TestApp.Content.Act(Entry, ControlAction.ScrollIntoView, row: 14);
            Wait();
            var tree = Entry.Bounds;
            StartFolding(10, ControlAction.Expand);
            await Assert.That(Entry.Total).IsEqualTo(RowCount + 11);

            // The row below the new ones still shows above its final place
            var top = Tree.MainPlace.ShownRows.Find(static shown => shown.Row == 21).Top;
            await Assert.That(GetRow(21).Bounds).IsNull();
            Input.MoveTo(new Point(tree.X + 100, tree.Y + top + 2));
            Click();
            RunFrame();
            await Assert.That(Selected).IsEqualTo("Row 11");
        }

        [Test]
        public async Task SelectionAndScrollRangeChangeAtOnceWhenARowCloses()
        {
            PressKey(SDL_Keycode.SDLK_TAB);
            PressKey(SDL_Keycode.SDLK_END);
            StartFolding(0, ControlAction.Collapse);

            await Assert.That(Entry.Total).IsEqualTo(1);
            await Assert.That(Entry.ScrollRange).IsEqualTo(0);
            await Assert.That(Selected).IsEqualTo("Row 0");
        }
    }
}
