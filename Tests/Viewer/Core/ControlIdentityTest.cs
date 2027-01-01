using System.Drawing;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;
using ValveResourceFormat.UI.Text;

namespace Tests.Viewer
{
    public class ControlIdentityTest
    {
        /// <summary>Tree with a single row.</summary>
        private sealed class SmallTree : TreeRows<string>
        {
            public SmallTree() => SetRoot("Root");

            protected override bool HasChildren(string item) => false;

            protected override ReadOnlySpan<string> GetChildren(string item) => [];

            protected override void AppendItemText(string item, ref DefaultInterpolatedStringHandler text) => text.AppendLiteral(item);

            protected override Icon GetItemIcon(string item) => AppIcons.Icons["File"];

            protected override bool HasMenu(string item) => true;
        }

        private readonly Fonts Fonts = new();
        private readonly List<Control> Built = [];

        private void Add(Ui ui, string name = "", [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
            => Built.Add(ui.Add<Control>(Role.Viewport, name, file, line));

        /// <summary>Builds the content, and returns the controls in build order.</summary>
        private Control[] Build(UiWindow window)
        {
            Built.Clear();
            window.Build(new Size(100, 100), 1, TimeSpan.Zero);
            return [.. Built];
        }

        [Test]
        public async Task ItemIsForgottenOnceItsPageIsBuiltWithoutIt()
        {
            var entry = new object();
            var showsList = true;
            var showsEntry = true;
            Control? list = null;

            var window = new UiWindow(Fonts, ui =>
            {
                if (!showsList)
                {
                    return;
                }

                list = ui.Add<Control>(Role.Viewport, "List", "List.cs", 1);

                using (ui.Enter(list))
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
            var firstList = list;

            showsEntry = false;
            Build(window);
            showsEntry = true;
            var afterTheEntryWasClosed = Build(window).Single();

            showsList = false;
            Build(window);
            showsList = true;
            var afterTheListWasLeftOut = Build(window).Single();

            await Assert.That(afterTheEntryWasClosed).IsNotSameReferenceAs(first);
            await Assert.That(afterTheListWasLeftOut).IsNotSameReferenceAs(afterTheEntryWasClosed);
            await Assert.That(list).IsSameReferenceAs(firstList);
        }

        /// <summary>The list and the viewer stay, because the page around them does.</summary>
        [Test]
        public async Task RowsAndTextThatTheBuildLeavesOutAreNotKeptInMemory()
        {
            SmallTree? rows = null;
            TextDocument? document = null;

            var window = new UiWindow(Fonts, ui =>
            {
                if (rows != null)
                {
                    ui.Tree("Tree", rows);
                }

                if (document != null)
                {
                    ui.TextViewer("Text", document, fontSize: 10);
                }
            });

            var (closedRows, closedDocument) = OpenAndClose();
            GC.Collect();

            await Assert.That(closedRows.IsAlive).IsFalse();
            await Assert.That(closedDocument.IsAlive).IsFalse();
            GC.KeepAlive(window);

            [MethodImpl(MethodImplOptions.NoInlining)]
            (WeakReference Rows, WeakReference Document) OpenAndClose()
            {
                rows = new SmallTree();
                document = new TextDocument(new TextBlock("Text".AsMemory()));
                var references = (new WeakReference(rows), new WeakReference(document));
                Build(window);
                window.Act(window.Describe()[0], ControlAction.Focus);
                Build(window);
                rows = null;
                document = null;
                Build(window);
                return references;
            }
        }

        [Test]
        public async Task SamePlaceTwiceThrowsInEveryBuildAndNamesTheLine()
        {
            var line = 0;
            var window = new UiWindow(Fonts, ui =>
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

#if DEBUG
        [Test]
        public async Task OpenMenuThatTheViewLeavesOutFailsAndNamesTheList()
        {
            using var app = new TestApp(new TestPlatform(), new Size(870, 600));
            app.ShowMainPage();
            var rows = new SmallTree();
            var tab = app.OpenTab("Tab", ui => ui.Tree("Folders", rows));

            app.Run(() => app.Content.Act(app.FindEntry("Folders", Role.Tree), ControlAction.Menu, row: 0));
            await Assert.That(tab.Error).IsTypeOf<InvalidOperationException>();
            await Assert.That(tab.Error!.Message).Contains("\"Folders\"", StringComparison.Ordinal);
        }
#endif
    }
}
