using System.Drawing;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace Tests.Viewer
{
    /// <summary>Tests of a tree and a list whose rows change while they show.</summary>
    public sealed class ChangingTreeTest : IDisposable
    {
        /// <summary>Numbers below 1000 at the top. Each one has ten children, which begin at 1000 times the number.</summary>
        private sealed class GrowingTree : TreeRows<int>
        {
            public void Show(params int[] items) => SetTopItems(items);

            public ListPlace AddSecondPlace() => AddPlace();

            /// <summary>Shows other items for a search, from the start of the list.</summary>
            public void Search(params int[] items)
            {
                SavePlaces();
                SetTopItems(items);
                ScrollToStart();
            }

            public void EndSearch(params int[] items)
            {
                SetTopItems(items);
                RestorePlaces();
            }

            protected override bool HasChildren(int item) => item < 1000;

            protected override ReadOnlySpan<int> GetChildren(int item) => Enumerable.Range(item * 1000, 10).ToArray();

            protected override void AppendItemText(int item, ref DefaultInterpolatedStringHandler text) => text.AppendFormatted(item);

            protected override Icon GetItemIcon(int item) => AppIcons.Icons["File"];
        }

        private readonly TestApp TestApp = new(new TestPlatform(), new Size(300, 200));
        private readonly GrowingTree Tree = new();

        private ControlEntry Entry => TestApp.Content.Describe().Find(static control => control.Role == Role.Tree)!;

        /// <summary>First visible row.</summary>
        private RowEntry Top => Entry.GetRows(0, Entry.Total).First(static row => row.Bounds != null);

        public ChangingTreeTest()
        {
            TestApp.App.Windows[0].BuildContent = ui => ui.Tree("Tree", Tree);
        }

        public void Dispose() => TestApp.Dispose();

        /// <summary>Runs a frame after a change of the items outside of the build.</summary>
        private void RunFrame()
        {
            TestApp.Content.SetOutdated();
            TestApp.RunFrame();
        }

        /// <summary>Scrolls down until a part of a row is hidden above the list.</summary>
        private void ScrollDown()
        {
            TestApp.Input.MoveTo(new Point(100, 100));
            TestApp.Input.TurnWheel(-1.3f);
            TestApp.RunFrame();
        }

        private void Act(ControlAction action, int row)
        {
            TestApp.Content.Act(Entry, action, row: row);
            RunFrame();
        }

        [Test]
        public async Task NewRowsShowAtTheStartUntilTheUserScrollsOrSelects()
        {
            Tree.Show(50, 60);
            RunFrame();
            Tree.Show(40, 50, 60);
            RunFrame();
            await Assert.That(Top.Text).IsEqualTo("40");

            // An opened row stays in place without a selection
            Act(ControlAction.Expand, 0);
            Tree.Show(30, 40, 50, 60);
            RunFrame();
            await Assert.That(Top.Text).IsEqualTo("40");

            Act(ControlAction.Select, Top.Index);
            Tree.Show(20, 30, 40, 50, 60);
            RunFrame();
            await Assert.That(Top.Text).IsEqualTo("40");
            await Assert.That(Entry.Value).IsEqualTo("40");
        }

        [Test]
        public async Task FirstVisibleRowStaysInPlaceWhenRowsAreAddedAndRemoved()
        {
            Tree.Show(50, 60, 70);
            RunFrame();
            Act(ControlAction.Expand, 1);
            Act(ControlAction.Expand, 0);
            Act(ControlAction.Select, 4);
            ScrollDown();
            var top = Top;

            Tree.Show(10, 20, 50, 55, 60, 70);
            RunFrame();
            await Assert.That(Top).IsEqualTo(top with { Index = top.Index + 2 });
            await Assert.That(Entry.Value).IsEqualTo("50003");

            Tree.Show(20, 50, 60, 70);
            RunFrame();
            await Assert.That(Top).IsEqualTo(top with { Index = top.Index + 1 });

            // The first visible row is gone, and the next one is too close to the start to stay in place
            Tree.Show(20, 60, 70);
            RunFrame();
            await Assert.That(Entry.Value).IsNull();
            await Assert.That(Entry.ScrollPosition).IsEqualTo(0);
        }

        [Test]
        [Arguments(20)]
        [Arguments(10)]
        public async Task ClosedRowAboveTheVisibleChildrenComesIntoView(int item)
        {
            Tree.Show([.. Enumerable.Range(1, 20)]);
            RunFrame();
            Act(ControlAction.Expand, item - 1);
            Act(ControlAction.ScrollIntoView, Entry.Total - 1);
            Act(ControlAction.ScrollIntoView, item);
            await Assert.That(Top.Index).IsEqualTo(item);

            Act(ControlAction.Collapse, item - 1);
            await Assert.That(Entry.GetRows(item - 1, 1).Single().Bounds).IsNotNull();
        }

        [Test]
        [Arguments(false)]
        [Arguments(true)]
        public async Task RowsThatChangeDuringAClickKeepTheSelection(bool isPressedBefore)
        {
            var rows = new TextRows(["a", "b", "c"]) { SelectedText = "a" };
            TestApp.App.Windows[0].BuildContent = ui => ui.PathList("Paths", rows);
            RunFrame();
            var place = TestApp.Content.Describe().Find(static control => control.Role == Role.ListBox)!.GetRows(1, 1).Single().Bounds!.Value;
            TestApp.Input.MoveTo(place.Location);

            if (isPressedBefore)
            {
                TestApp.Input.Press();
                TestApp.RunFrame();
            }

            TestApp.Post(() => rows.Set(["a", "b"]));

            if (!isPressedBefore)
            {
                TestApp.Input.Press();
            }

            TestApp.Input.Release();
            TestApp.RunFrame();
            await Assert.That(rows.SelectedText).IsEqualTo("a");

            // Below the last row, the same click clears the selection
            TestApp.Input.Click(place.Location + new Size(0, 5 * place.Height));
            TestApp.RunFrame();
            await Assert.That(rows.SelectedText).IsNull();
        }

        [Test]
        public async Task TwoTreesWithTheSameRowsScrollOnTheirOwnAndReturnAfterASearch()
        {
            var secondPlace = Tree.AddSecondPlace();
            var showsSecond = true;

            TestApp.App.Windows[0].BuildContent = ui =>
            {
                using (ui.Split())
                {
                    using (ui.Area())
                    {
                        ui.Tree("Tree", Tree);
                    }

                    if (showsSecond)
                    {
                        using (ui.Area())
                        {
                            ui.Tree("Second tree", Tree, place: secondPlace);
                        }
                    }
                }
            };

            Tree.Show(50, 60);
            RunFrame();
            Act(ControlAction.Expand, 1);
            Act(ControlAction.Expand, 0);
            ScrollDown();
            var top = Top;

            // The first tree is scrolled, and the second one is still at the start
            Tree.Show(40, 50, 60);
            RunFrame();
            await Assert.That(Top).IsEqualTo(top with { Index = top.Index + 1 });
            await Assert.That(secondPlace.TopRow).IsEqualTo(0);

            // The second tree is hidden meanwhile, as in a tab that is not selected
            showsSecond = false;
            Act(ControlAction.Select, Top.Index + 1);
            Tree.Search(60);
            RunFrame();
            await Assert.That(Top.Text).IsEqualTo("60");
            await Assert.That(Entry.ScrollPosition).IsEqualTo(0);
            Tree.EndSearch(30, 40, 50, 60);
            showsSecond = true;
            RunFrame();
            await Assert.That(Top).IsEqualTo(top with { Index = top.Index + 2 });
            await Assert.That(secondPlace.TopRow).IsEqualTo(1);
        }
    }
}
