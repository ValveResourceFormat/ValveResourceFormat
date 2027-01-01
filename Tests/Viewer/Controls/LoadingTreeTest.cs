using System.Drawing;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using SDL;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace Tests.Viewer
{
    /// <summary>Tests of a tree that loads the children of a row when the user opens the row.</summary>
    public sealed class LoadingTreeTest : IDisposable
    {
        /// <summary>Row "top" with the open row "group", and "item" below that one, whose children load.</summary>
        private sealed class SlowTree : TreeRows<string>
        {
            /// <summary>Children of "item" after the load, or null before.</summary>
            private string[]? Loaded;

            /// <summary>Source for the result of the current load, which is null for a failure.</summary>
            public TaskCompletionSource<string[]?> Loading { get; private set; } = new();

            public int LoadCount { get; private set; }

            public SlowTree()
            {
                Open("group");
                SetRoot("top");
            }

            protected override bool HasChildren(string item) => item is "top" or "group" || (item == "item" && Loaded is { Length: > 0 });

            protected override bool NeedsLoad(string item) => item == "item" && Loaded == null;

            protected override async Task LoadChildrenAsync(Job job, string item)
            {
                LoadCount++;
                Loading = new TaskCompletionSource<string[]?>(TaskCreationOptions.RunContinuationsAsynchronously);
                Loaded = await job.Wait(Loading.Task);
            }

            protected override ReadOnlySpan<string> GetChildren(string item) => item switch
            {
                "top" => new[] { "group" },
                "group" => new[] { "item" },
                _ => Loaded,
            };

            protected override void AppendItemText(string item, ref DefaultInterpolatedStringHandler text) => text.AppendLiteral(item);

            protected override string? GetItemTooltip(string item) => item == "item" ? "First\nSecond" : null;
        }

        private readonly TestApp TestApp = new(new TestPlatform(), new Size(300, 200));
        private readonly SlowTree Tree = new();

        private TimeSpan Time = TimeSpan.FromSeconds(100);

        private ControlEntry Entry => TestApp.Content.Describe().Find(static control => control.Role == Role.Tree)!;

        private RowEntry Item => Entry.GetRows(0, Entry.Total).Single(static row => row.Text == "item");

        public LoadingTreeTest()
        {
            var page = new Page(ui => ui.Tree("Tree", Tree), jobs: TestApp.App.Jobs);
            TestApp.App.Windows[0].BuildContent = ui => ui.BuildPage(page);
            RunFrames();
        }

        public void Dispose() => TestApp.Dispose();

        private void RunFrames()
        {
            for (var i = 0; i < 4; i++)
            {
                TestApp.Input.Time = Time;
                TestApp.RunFrame(Time);
            }
        }

        private void Act(ControlAction action, int row)
        {
            TestApp.Post(() => TestApp.Content.Act(Entry, action, row: row));
            RunFrames();
        }

        private void Click(bool isOnArrow)
        {
            var place = Item.Bounds!.Value;
            var x = isOnArrow ? place.X + place.Height * 3 / 2 : place.Right - 10;
            TestApp.Input.Click(new Point(x, place.Y + place.Height / 2));
            RunFrames();
        }

        /// <summary>Ends the load, and waits until the tree has got the result.</summary>
        private void EndLoad(string[]? children)
        {
            Tree.Loading.SetResult(children);
            TestApp.RunUntil(() => TestApp.App.Jobs.GetRunningJobs().Length == 0);
            RunFrames();
        }

        [Test]
        [Arguments("arrow")]
        [Arguments("click")]
        [Arguments("double click")]
        [Arguments("Right")]
        [Arguments("Enter")]
        [Arguments("tool")]
        public async Task RowOpensOnceItsChildrenAreThere(string way)
        {
            TestApp.Focus("Tree");

            switch (way)
            {
                case "arrow":
                    Click(isOnArrow: true);
                    break;
                case "click":
                    Click(isOnArrow: false);
                    break;
                case "double click":
                    Click(isOnArrow: false);
                    Click(isOnArrow: false);
                    break;
                case "Right":
                    TestApp.Input.Type(SDL_Keycode.SDLK_END);
                    TestApp.Input.PressKey(SDL_Keycode.SDLK_RIGHT);
                    TestApp.Input.PressKey(SDL_Keycode.SDLK_RIGHT, isRepeat: true);
                    TestApp.Input.ReleaseKey(SDL_Keycode.SDLK_RIGHT);
                    break;
                case "Enter":
                    TestApp.Input.Type(SDL_Keycode.SDLK_END);
                    TestApp.Input.Type(SDL_Keycode.SDLK_RETURN);
                    break;
                default:
                    Act(ControlAction.Expand, 2);
                    break;
            }

            RunFrames();
            var isOpenBefore = Item.IsExpanded;
            EndLoad(["a", "b"]);

            await Assert.That(isOpenBefore).IsFalse();
            await Assert.That(Item.IsExpanded).IsTrue();
            await Assert.That(Entry.Total).IsEqualTo(5);
            await Assert.That(Tree.LoadCount).IsEqualTo(1);
        }

        [Test]
        public async Task DoubleClickKeepsTheRowOpenThatItsFirstClickHasOpened()
        {
            Click(isOnArrow: false);
            EndLoad(["a", "b"]);
            Click(isOnArrow: false);
            var isOpenAfterDoubleClick = Item.IsExpanded;

            // The next click begins another double click
            Time += TimeSpan.FromSeconds(5);
            RunFrames();
            Click(isOnArrow: false);
            Click(isOnArrow: false);

            await Assert.That(isOpenAfterDoubleClick).IsTrue();
            await Assert.That(Item.IsExpanded).IsFalse();
        }

        [Test]
        public async Task FailedLoadKeepsTheArrowAndAnEmptyOneTakesItAway()
        {
            Act(ControlAction.Expand, 2);
            EndLoad(null);
            var afterFailure = Item.IsExpanded;

            Act(ControlAction.Expand, 2);
            EndLoad([]);

            await Assert.That(afterFailure).IsFalse();
            await Assert.That(Tree.LoadCount).IsEqualTo(2);
            await Assert.That(Item.IsExpanded).IsNull();
        }

        [Test]
        public async Task RowThatLoadsBelowAClosedOneIsOpenLater()
        {
            Act(ControlAction.Expand, 2);
            Act(ControlAction.Collapse, 1);
            EndLoad(["a", "b"]);
            var closedCount = Entry.Total;
            Act(ControlAction.Expand, 1);

            await Assert.That(closedCount).IsEqualTo(2);
            await Assert.That(Entry.Total).IsEqualTo(5);
        }

        [Test]
        public async Task LateLoadKeepsTheRowInViewThatTheUserWentTo()
        {
            Click(isOnArrow: false);
            TestApp.Input.Type(SDL_Keycode.SDLK_HOME);
            RunFrames();
            EndLoad([.. Enumerable.Range(0, 50).Select(static index => $"Child {index}")]);

            await Assert.That(Item.IsExpanded).IsTrue();
            await Assert.That(Entry.Value).IsEqualTo("top");
            await Assert.That(Entry.ScrollPosition).IsEqualTo(0);
        }

        [Test]
        public async Task TooltipIsTheOneOfTheRow()
        {
            var place = Item.Bounds!.Value;
            TestApp.Input.MoveTo(place.Location + new Size(5, 5));
            RunFrames();
            var tooltip = Entry.Description;

            TestApp.Input.MoveTo(new Point(place.X + 5, place.Y - 5));
            RunFrames();

            await Assert.That(tooltip).IsEqualTo("First\nSecond");
            await Assert.That(Item.Description).IsEqualTo(tooltip);
            await Assert.That(Entry.Description).IsNullOrEmpty();
        }
    }
}
