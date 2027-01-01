using System.Collections.Immutable;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using SDL;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace Tests.Viewer
{
    /// <summary>Tests of the paths and check boxes of a tree, and of its mouse and keys.</summary>
    public sealed class CheckTreeTest : IDisposable
    {
        private readonly TestPlatform Platform = new();
        private readonly TestApp TestApp;

        /// <summary>Changes that the view got, such as "+Path" for a checked item.</summary>
        private readonly List<string> Changes = [];

        private ImmutableHashSet<string> Checked = [];

        private TimeSpan Time = TimeSpan.FromSeconds(100);

        private ControlEntry Entry => TestApp.FindEntry("Tree", Role.Tree);

        /// <summary>Shown rows from top to bottom, each with a dot for each parent and a plus when checked.</summary>
        private string Rows => string.Join(' ', Entry.GetRows(0, Entry.Total).Select(Describe));

        private string Focused => Entry.GetRows(0, Entry.Total).Single(static row => row.IsFocused).Text;

        public CheckTreeTest()
        {
            TestApp = new TestApp(Platform, new Size(300, 300));
        }

        public void Dispose() => TestApp.Dispose();

        private static string Describe(RowEntry row)
        {
            var sign = row.IsChecked == true ? "+" : "";
            return new string('.', row.Depth) + sign + row.Text;
        }

        private void Show(bool startsFolded, string[] paths, params string[] checkedAtStart)
        {
            var items = new CheckItems(paths, checkedAtStart.Contains, out Checked);
            var rows = new CheckRows(items, startsFolded);

            TestApp.App.Windows[0].BuildContent = ui =>
            {
                if (ui.CheckTree("Tree", rows, Checked) is { } change)
                {
                    var sign = change.IsChecked ? "+" : "-";
                    Changes.Add(sign + change.Path);
                    Checked = items.Check(Checked, change.Path, change.IsChecked);
                }
            };
            Wait();
        }

        /// <summary>Runs a frame, and ends all transitions and double clicks.</summary>
        private void Wait()
        {
            TestApp.Input.Time = Time;
            TestApp.RunFrame(Time);
            Time += TimeSpan.FromSeconds(2);
            TestApp.Input.Time = Time;
            TestApp.RunFrame(Time);
        }

        private void Type(SDL_Keycode key)
        {
            TestApp.Input.Type(key);
            Wait();
        }

        /// <summary>Gets the arrow of a top row, or a point right of the text.</summary>
        private Point GetPoint(int row, bool isArrow)
        {
            var place = Entry.GetRows(row, 1).Single().Bounds!.Value;
            var x = isArrow ? place.X + place.Height / 2 : place.Right - 5;
            return new Point(x, place.Y + place.Height / 2);
        }

        [Test]
        [Arguments("Clip/Player|Sky|clip/Other|Clip", "Clip .+Player .Other +Sky")]
        [Arguments("Group/Player|Group/Inner/Sky", "+Group .+Player .+Inner ..+Sky")]
        [Arguments("Group/Player|Group/Other", "Group .+Player .Other")]
        [Arguments("Player|PLAYER|other", "Player other")]
        [Arguments("|/a|b/|b//c|d\\e", "a b . ..c d\\e")]
        public async Task PathsBecomeRowsWithTheirFirstSpelling(string paths, string expected)
        {
            Show(startsFolded: false, paths.Split('|'), "Clip/Player", "Sky", "Group/Player", "Group/Inner/Sky", "Player");
            await Assert.That(Rows).IsEqualTo(expected);
        }

        [Test]
        public async Task ChangeTakesAlongOnlyWhatIsBelow()
        {
            var items = new CheckItems(["Tool/Clip/Player", "Tool/Clip/Grenades", "Tool/Sky", "Tools"], static _ => true, out var all);

            var changed = items.Check(all, "tool/CLIP", isChecked: false);
            await Assert.That(string.Join(' ', changed.Order(StringComparer.Ordinal))).IsEqualTo("Tool Tool/Sky Tools");
            await Assert.That(items.Check(changed, "Tool/Clip/Player", isChecked: false)).IsSameReferenceAs(changed);
            await Assert.That(items.Check(changed, "Clip", isChecked: true)).IsSameReferenceAs(changed);

            // The group is checked already, but not everything below
            await Assert.That(items.Check(changed, "Tool", isChecked: true).SetEquals(all)).IsTrue();
        }

        [Test]
        [Arguments(false, 0, false, 0, "+Group Other", "+Group")]
        [Arguments(false, 0, false, 1, "Group Other", "")]
        [Arguments(true, 0, true, 0, "Group .Inner Other", "")]
        [Arguments(true, 0, false, 0, "Group Other", "")]
        [Arguments(false, 0, true, 0, "Group Other", "")]
        [Arguments(true, 1, false, 1, "Group +Other", "+Other")]
        public async Task ClickCountsOnlyOnTheSamePartOfARow(bool pressesArrow, int pressed, bool releasesArrow, int released, string rows, string changes)
        {
            Show(startsFolded: true, ["Group/Inner", "Other"]);

            TestApp.Input.MoveTo(GetPoint(pressed, pressesArrow));
            TestApp.Input.Press();
            TestApp.Input.MoveTo(GetPoint(released, releasesArrow));
            TestApp.Input.Release();
            Wait();

            await Assert.That(Rows).IsEqualTo(rows);
            await Assert.That(string.Join(' ', Changes)).IsEqualTo(changes);
        }

        [Test]
        public async Task ArrowsOfTwoGroupsOpenBothInOneFrame()
        {
            Show(startsFolded: true, ["First/a", "Second/b"]);
            var second = GetPoint(1, isArrow: true);

            TestApp.Input.Click(GetPoint(0, isArrow: true));
            TestApp.Input.Click(second);
            Wait();
            await Assert.That(Rows).IsEqualTo("First .a Second .b");
        }

        [Test]
        public async Task QuickClicksAndAHeldSpaceEachCountOnce()
        {
            Show(startsFolded: true, ["Group/Inner", "Other"]);

            TestApp.Input.Click(GetPoint(0, isArrow: false));
            TestApp.Input.Click(GetPoint(0, isArrow: false));
            Wait();
            await Assert.That(string.Join(' ', Changes)).IsEqualTo("+Group -Group");

            TestApp.Input.PressKey(SDL_Keycode.SDLK_SPACE);
            TestApp.Input.PressKey(SDL_Keycode.SDLK_SPACE, isRepeat: true);
            TestApp.Input.ReleaseKey(SDL_Keycode.SDLK_SPACE);
            Wait();
            await Assert.That(string.Join(' ', Changes)).IsEqualTo("+Group -Group +Group");

            // Folding hides the row with the focus
            Type(SDL_Keycode.SDLK_RIGHT);
            Type(SDL_Keycode.SDLK_RIGHT);
            await Assert.That(Focused).IsEqualTo("Inner");
            TestApp.Input.Click(GetPoint(0, isArrow: true));
            Wait();
            await Assert.That(Focused).IsEqualTo("Group");

            Type(SDL_Keycode.SDLK_RETURN);
            await Assert.That(Rows).IsEqualTo("+Group Other");
        }

        [Test]
        public async Task OnlyTopRowStaysOpen()
        {
            Show(startsFolded: true, ["Root/Group/Inner", "Root/Other"]);
            await Assert.That(Rows).IsEqualTo("Root .Group .Other");

            TestApp.Content.Act(Entry, ControlAction.Focus);
            Type(SDL_Keycode.SDLK_LEFT);
            await Assert.That(TestApp.Content.Act(Entry, ControlAction.Collapse, row: 0)).IsFalse();
            await Assert.That(Rows).IsEqualTo("Root .Group .Other");

            Type(SDL_Keycode.SDLK_RIGHT);
            await Assert.That(Focused).IsEqualTo("Group");
        }

        /// <summary>Gets the length of the only thumb in the picture, in pixels.</summary>
        private float GetThumbLength()
        {
            // The same number in both orders of the channels, because the color is gray
            var color = (uint)Theme.Current.ScrollThumb.ToArgb();
            var place = TestApp.Content.DrawList.Rects.ToArray().Single(rect => rect.TopLeftColor == color).Place;
            return place.W - place.Y;
        }

        [Test]
        [Arguments(true, ControlAction.Expand)]
        [Arguments(true, ControlAction.Collapse)]
        [Arguments(false, ControlAction.Expand)]
        [Arguments(false, ControlAction.Collapse)]
        public async Task ThumbFollowsEvenlyWhenMoreRowsFoldThanFit(bool isInSidebar, ControlAction action)
        {
            var paths = Enumerable.Range(0, 300).Select(static i => $"Group/{i}").Concat(Enumerable.Range(0, 20).Select(static i => $"Row {i}"));
            var rows = new CheckRows(new CheckItems(paths, static _ => false, out _), startsFolded: action == ControlAction.Expand);

            TestApp.App.Windows[0].BuildContent = ui =>
            {
                if (!isInSidebar)
                {
                    ui.Tree("Tree", rows);
                    return;
                }

                using (ui.Scroll("Sidebar"))
                {
                    ui.CheckTree("Tree", rows, Checked);
                }
            };
            Wait();

            Platform.InputSettings = Platform.InputSettings with { RunsTransitions = true };
            var start = GetThumbLength();
            var length = start;
            var steps = new List<float>();
            TestApp.Content.Act(Entry, action, row: 0);

            for (var i = 0; i <= 12; i++)
            {
                TestApp.RunFrame(Time);
                var next = GetThumbLength();
                steps.Add(Math.Abs(next - length));
                length = next;
                Time += Transition.Length / 12;
            }

            await Assert.That(steps[0]).IsEqualTo(0);
            await Assert.That(steps.Max()).IsBetween(1, Math.Abs(length - start) / 3);
            await Assert.That(steps[^1]).IsLessThanOrEqualTo(1);
        }
    }
}
