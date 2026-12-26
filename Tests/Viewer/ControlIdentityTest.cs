using System.Drawing;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Source2Viewer.UI.Core;
using Source2Viewer.UI.Text;

namespace Tests.Viewer
{
    public class ControlIdentityTest
    {
        /// <summary>Entry with the same hash code as all others, and equal to entries of the same name.</summary>
        private sealed record Entry(string Name)
        {
            public override int GetHashCode() => 1;
        }

        private readonly Fonts fonts = new();
        private readonly List<Control> built = [];

        private void Add(Ui ui, string name = "", [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
            => built.Add(ui.Add<Control>(Role.Viewport, name, file, line));

        /// <summary>Builds the content, and returns the controls in build order.</summary>
        private Control[] Build(UiWindow window)
        {
            built.Clear();
            window.Build(new Size(100, 100), 1, TimeSpan.Zero);
            return [.. built];
        }

        [Test]
        public async Task ControlIsKnownByItsPlaceInTheCode()
        {
            var shows = true;
            var name = "First";

            var window = new UiWindow(fonts, ui =>
            {
                if (shows)
                {
                    Add(ui, "Sometimes");
                }

                Add(ui, name);
                Add(ui, "Same name");
                Add(ui, "Same name");
            });

            var first = Build(window);

            shows = false;
            name = "Second";
            var without = Build(window);

            shows = true;
            var again = Build(window);

            await Assert.That(first.Distinct().Count()).IsEqualTo(4);
            await Assert.That(without.SequenceEqual(first.Skip(1))).IsTrue();
            await Assert.That(without[0].Name).IsEqualTo("Second");

            // Controls survive a build that leaves them out
            await Assert.That(again.SequenceEqual(first)).IsTrue();
        }

        [Test]
        public async Task ItemIsKnownByItsObject()
        {
            List<object> entries = [new Entry("Same"), new Entry("Same"), "text", new Entry("Other")];

            var window = new UiWindow(fonts, ui =>
            {
                foreach (var entry in entries)
                {
                    using (ui.Item(entry))
                    {
                        Add(ui);
                    }
                }
            });

            var before = Build(window);

            // The strings are equal, but different objects
            entries = [entries[3], new string("text".AsSpan()), entries[1], entries[0]];
            var after = Build(window);

            await Assert.That(before.Distinct().Count()).IsEqualTo(4);
            await Assert.That(after.SequenceEqual(before.Reverse())).IsTrue();
        }

        [Test]
        public async Task ItemIsForgottenOnceItsParentIsBuiltWithoutIt()
        {
            var entry = new Entry("Tab");
            var showsList = true;
            var showsEntry = true;

            var window = new UiWindow(fonts, ui =>
            {
                if (!showsList)
                {
                    return;
                }

                using (ui.Enter(ui.Add<Control>(Role.Viewport, "List", "List.cs", 1)))
                {
                    if (showsEntry)
                    {
                        using (ui.Item(entry))
                        {
                            Add(ui);
                        }
                    }
                }
            });

            var first = Build(window).Single();

            showsList = false;
            Build(window);
            showsList = true;
            var afterTheListWasHidden = Build(window).Single();

            showsEntry = false;
            Build(window);
            showsEntry = true;
            var afterTheEntryWasClosed = Build(window).Single();

            await Assert.That(afterTheListWasHidden).IsSameReferenceAs(first);
            await Assert.That(afterTheEntryWasClosed).IsNotSameReferenceAs(first);
        }

        [Test]
        public async Task ClosedItemIsNotKeptInMemory()
        {
            var entries = new List<object>();
            var window = new UiWindow(fonts, ui =>
            {
                foreach (var entry in entries)
                {
                    using (ui.Item(entry))
                    {
                        Add(ui);
                    }
                }
            });

            var closed = OpenAndClose();
            GC.Collect();

            await Assert.That(closed.IsAlive).IsFalse();
            GC.KeepAlive(window);

            [MethodImpl(MethodImplOptions.NoInlining)]
            WeakReference OpenAndClose()
            {
                var entry = new Entry("Tab");
                entries.Add(entry);
                Build(window);
                entries.Clear();
                Build(window);
                return new WeakReference(entry);
            }
        }

        [Test]
        public async Task PagesOfTheSameViewShareNoControl()
        {
            var left = new Page();
            var right = new Page();
            var showsLeft = true;

            void BuildView(Ui ui)
            {
                Add(ui);
                Add(ui);
            }

            var window = new UiWindow(fonts, ui =>
            {
                using (ui.Row())
                {
                    if (showsLeft)
                    {
                        using (ui.Page(left))
                        {
                            BuildView(ui);
                        }
                    }

                    using (ui.Page(right))
                    {
                        BuildView(ui);
                    }
                }
            });

            var both = Build(window);
            showsLeft = false;
            var onlyRight = Build(window);

            // A page keeps the controls when moved to another window
            var secondWindow = new UiWindow(fonts, ui =>
            {
                using (ui.Page(left))
                {
                    BuildView(ui);
                }
            });
            var moved = Build(secondWindow);

            await Assert.That(both.Distinct().Count()).IsEqualTo(4);
            await Assert.That(onlyRight.SequenceEqual(both.Skip(2))).IsTrue();
            await Assert.That(moved.SequenceEqual(both.Take(2))).IsTrue();
        }

        [Test]
        public async Task SamePlaceTwiceThrowsInEveryBuildAndNamesTheLine()
        {
            var line = 0;
            var window = new UiWindow(fonts, ui =>
            {
                for (var i = 0; i < 2; i++)
                {
                    line = GetLine() + 1;
                    Add(ui);
                }
            });

            for (var i = 0; i < 2; i++)
            {
                var error = await Assert.That(() => Build(window)).Throws<InvalidOperationException>();
                await Assert.That(error!.Message).Contains($"{nameof(ControlIdentityTest)}.cs:{line} ", StringComparison.Ordinal);
            }

            static int GetLine([CallerLineNumber] int line = 0) => line;
        }

        [Test]
        public async Task SamePlaceIsAnotherControlUnderAnotherParent()
        {
            var window = new UiWindow(fonts, ui =>
            {
                Control? parent = null;

                for (var i = 0; i < 3; i++)
                {
                    using (parent == null ? ui.Column() : ui.Enter(parent))
                    {
                        parent = ui.Add<Control>(Role.Viewport, "", "List.cs", 1);
                        built.Add(parent);
                    }
                }
            });

            var first = Build(window);
            var second = Build(window);

            await Assert.That(first.Distinct().Count()).IsEqualTo(3);
            await Assert.That(second.SequenceEqual(first)).IsTrue();
        }

        [Test]
        public async Task SamePlaceIsAnotherControlWithAnotherType()
        {
            var isBox = true;
            var window = new UiWindow(fonts, ui =>
            {
                if (isBox)
                {
                    built.Add(ui.Add<TestBox>(Role.Viewport, "", "List.cs", 1));
                }
                else
                {
                    built.Add(ui.Add<Control>(Role.Viewport, "", "List.cs", 1));
                }
            });

            var box = Build(window).Single();
            isBox = false;
            var control = Build(window).Single();
            isBox = true;
            var boxAgain = Build(window).Single();

            await Assert.That(control).IsNotSameReferenceAs(box);
            await Assert.That(boxAgain).IsSameReferenceAs(box);
        }
    }
}
