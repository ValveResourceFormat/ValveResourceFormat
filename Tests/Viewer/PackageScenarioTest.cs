using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using SDL;
using ValvePak;
using ValveResourceFormat.App.Configuration;
using ValveResourceFormat.App.Export;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.FileTypes;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.App.PackageBrowser;
using ValveResourceFormat.App.Platform;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Core;

namespace Tests.Viewer
{
    /// <summary>Scenarios of opening, reading and closing a package and its texts, with checks after each step.</summary>
    [NotInParallel(nameof(Settings))]
    public sealed class PackageScenarioTest : IDisposable
    {
        // Not a temporary folder. The search for the game looks into all folders beside, and there can be many.
        private readonly string Folder = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, $"{nameof(PackageScenarioTest)}-{Guid.NewGuid()}")).FullName;
        private readonly string PackagePath;
        private readonly string LongText = string.Join("\r\n", Enumerable.Range(1, 500).Select(static line => $"Line {line}"));

        private readonly TestPlatform Platform = new();
        private readonly TestApp TestApp;

        /// <summary>Loads that wait, by the name of the file. The rest of the load reads the package, also after a cancel.</summary>
        private readonly Dictionary<string, TaskCompletionSource> Held = [];

        /// <summary>Time of the last step.</summary>
        private TimeSpan Time;

        private Application App => TestApp.App;

        private TabList Tabs => App.ActiveTabs;

        private UiWindow Content => TestApp.Content;

        /// <summary>Titles of the tabs with the selected one in brackets, and the name of the control with the focus.</summary>
        private string Shown => $"{TestApp.Titles}: {TestApp.FocusedName}";

        private bool IsPackageOpen => FileCheck.IsOpen(PackagePath);

        public PackageScenarioTest()
        {
            PackagePath = Path.Combine(Folder, "test.vpk");

            using (var package = new Package())
            {
                package.AddFile("a.txt", "Text a"u8.ToArray());
                package.AddFile("b.txt", Encoding.UTF8.GetBytes(LongText));
                package.Write(PackagePath);
            }

            TestApp = new TestApp(Platform, new Size(800, 600), LoadAsync);
            TestApp.ShowMainPage();
        }

        public void Dispose()
        {
            TestApp.Dispose();
            Directory.Delete(Folder, recursive: true);
        }

        private async Task<IViewer> LoadAsync(VrfGuiContext context, CancellationToken cancellationToken)
        {
            if (Held.TryGetValue(Path.GetFileName(context.FileName), out var held))
            {
                await held.Task;

                // A closed package would throw here
                context.CurrentPackage!.ReadEntry(context.Entry!, out _);
            }

            return await ViewerFactory.CreateAndLoadAsync(context, cancellationToken);
        }

        private TaskCompletionSource Hold(string fileName)
            => Held[fileName] = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>Runs two frames, the second of them after all delays and motions.</summary>
        private void RunFrames()
        {
            TestApp.Input.Time = Time;
            TestApp.RunFrame(Time);
            Time += TimeSpan.FromSeconds(2);
            TestApp.RunFrame(Time);
            TestApp.Input.Time = Time;
        }

        private void PressKey(SDL_Keycode key, SDL_Keymod modifiers = SDL_Keymod.SDL_KMOD_NONE)
        {
            TestApp.Input.Type(key, modifiers);
            RunFrames();
        }

        private void PressCtrl(SDL_Keycode key) => PressKey(key, SDL_Keymod.SDL_KMOD_LCTRL);

        private void WaitForLoad(string title)
        {
            TestApp.RunUntil(() => Tabs.Tabs.Any(tab => tab.Title == title && (tab.View != null || tab.Error != null)));
            RunFrames();
        }

        private void OpenPackage()
        {
            TestApp.Post(() => App.OpenFiles([PackagePath]));
            RunFrames();
            WaitForLoad("test.vpk");
        }

        /// <summary>Opens a file from the tree by typing the name, without waiting for the load.</summary>
        private void OpenWithKeys(string fileName)
        {
            TestApp.Input.TypeText(fileName[..1]);
            RunFrames();
            PressKey(SDL_Keycode.SDLK_RETURN);
        }

        private void DoubleClick(string fileName)
        {
            var row = Content.Describe().Single(static entry => entry.Role == Role.Tree).GetRows(0, int.MaxValue).Single(row => row.Text == fileName);
            var place = row.Bounds!.Value;
            var middle = place.Location + place.Size / 2;
            TestApp.Input.Click(middle);
            TestApp.Input.Click(middle);
            RunFrames();
        }

        private void Close(string title)
        {
            TestApp.Post(() => Tabs.RequestClose(Tabs.Tabs.Single(tab => tab.Title == title)));
            RunFrames();
        }

        private async Task Check(string shown)
        {
            await Assert.That(Shown).IsEqualTo(shown);
            await Assert.That(IsPackageOpen).IsTrue();
        }

        /// <summary>Waits until the package has closed, and checks that nothing has failed.</summary>
        private async Task CheckClosed()
        {
            TestApp.RunUntil(() => !IsPackageOpen);

            var errors = Log.ReadFrom(0).Where(line => line.Category == Log.Category.ERROR && line.Message.Contains(Folder, StringComparison.Ordinal));
            await Assert.That(errors).IsEmpty();
        }

        [Test]
        public async Task TextOfAPackageIsReadAndOutlivesThePackage()
        {
            OpenPackage();
            await Check("[test.vpk]: Folders");

            DoubleClick("b.txt");
            WaitForLoad("b.txt");
            await Check("test.vpk [b.txt]: Text");
            await Assert.That(Platform.WindowTitle).EndsWith($"b.txt \u2190 {PackagePath}");

            PressKey(SDL_Keycode.SDLK_PAGEDOWN);
            PressCtrl(SDL_Keycode.SDLK_C);
            var line = Platform.CopiedText;
            TestApp.Window.RequestFrame(new Size(500, 400), 1);
            RunFrames();
            await Check("test.vpk [b.txt]: Text");
            PressCtrl(SDL_Keycode.SDLK_C);
            await Assert.That(line).IsNotEqualTo("Line 1");
            await Assert.That(Platform.CopiedText).IsEqualTo(line);

            PressCtrl(SDL_Keycode.SDLK_A);
            PressCtrl(SDL_Keycode.SDLK_C);
            await Assert.That(Platform.CopiedText).IsEqualTo(LongText);

            var held = Hold("a.txt");
            PressCtrl(SDL_Keycode.SDLK_2);
            await Check("[test.vpk] b.txt: Folders");
            OpenWithKeys("a.txt");
            await Check("test.vpk [a.txt] b.txt: ");
            await Assert.That(Content.Describe().Exists(static entry => entry.Role == Role.ProgressBar)).IsTrue();
            RepeatedFrame.AllocatesNothing(() => Content.Build(new Size(500, 400), 1, Time += TimeSpan.FromMilliseconds(16)));

            // The cancelled load still reads the package afterwards
            var context = App.ActiveTab.Context!;
            PressCtrl(SDL_Keycode.SDLK_W);
            await Check("[test.vpk] b.txt: Folders");
            var package = ClosePackage();
            await Check("[b.txt]: Text");
            held.SetResult();
            TestApp.RunUntil(() => context.DisposalCompleted.IsCompleted);
            RunFrames();
            await Check("[b.txt]: Text");

            GC.Collect();
            await Assert.That(package.IsAlive).IsFalse();

            PressCtrl(SDL_Keycode.SDLK_W);
            await Assert.That(Shown).IsEqualTo(": Text");
            await CheckClosed();

            [MethodImpl(MethodImplOptions.NoInlining)]
            WeakReference ClosePackage()
            {
                var tab = new WeakReference(Tabs.Selected);
                PressCtrl(SDL_Keycode.SDLK_W);
                return tab;
            }
        }

        [Test]
        public async Task ExportFromTheMenuOutlivesThePackage()
        {
            var otherPath = Path.Combine(Folder, "other.txt");
            var output = Path.Combine(Folder, "copy.txt");
            await File.WriteAllTextAsync(otherPath, "Other text");
            OpenPackage();

            // The export waits as long as others take all slots
            var slots = 0;

            while (await PackageExporter.Slots.WaitAsync(TimeSpan.Zero))
            {
                slots++;
            }

            try
            {
                Platform.SavedFile = new ChosenFile(output, TypeIndex: 0);
                TestApp.Input.TypeText("b");
                PressKey(SDL_Keycode.SDLK_APPLICATION);
                await Check("[test.vpk]: Folders");
                PressKey(SDL_Keycode.SDLK_E);
                TestApp.RunUntil(() => App.Tasks.Count == 1);
                RunFrames();
                var export = App.Tasks[0];
                await Check("[test.vpk]: Folders");
                await Assert.That(TestApp.FindEntry("Path", Role.Label).Value).IsEqualTo(output);

                PressCtrl(SDL_Keycode.SDLK_W);
                await Check(": Text");
                await Assert.That(export.HasEnded).IsFalse();

                TestApp.Input.Click(TestApp.Find("Cancel"));
                TestApp.RunUntil(() => export.HasEnded);
                RunFrames();
                await Assert.That(TestApp.FindEntry("Step", Role.Label).Value).IsEqualTo(export.Result);
                await CheckClosed();

                TestApp.Post(() => App.OpenFiles([otherPath]));
                RunFrames();
                WaitForLoad("other.txt");
                await Assert.That(Shown).IsEqualTo("[other.txt]: Text");
                await Assert.That(File.Exists(output)).IsFalse();
            }
            finally
            {
                PackageExporter.Slots.Release(slots);
            }
        }

        /// <summary>Texts of the rows in a tree or table, with one ">" for each parent.</summary>
        private string GetRows(string name, Role role)
            => string.Join(' ', TestApp.FindEntry(name, role).GetRows(0, int.MaxValue).Select(static row => new string('>', row.Depth) + row.Text));

        /// <summary>Chooses "Edit this VPK" in the menu of the top row.</summary>
        private void EditPackage()
        {
            TestApp.Run(() => Content.Act(TestApp.FindEntry("Folders", Role.Tree), ControlAction.Menu, row: 0));
            RunFrames();
            TestApp.Click("Edit this VPK");
            RunFrames();
        }

        /// <summary>Opens the menu of empty space in the list, and creates a folder with the keys.</summary>
        /// <param name="name">Name to type.</param>
        /// <param name="opensByKey">Whether the menu key opens the menu, and not the right button.</param>
        private void CreateFolder(string name, bool opensByKey = false)
        {
            var list = TestApp.FindEntry("Files", Role.ListBox);

            if (opensByKey)
            {
                TestApp.Run(() => Content.Act(list, ControlAction.Focus));
                PressKey(SDL_Keycode.SDLK_APPLICATION);
            }
            else
            {
                var place = list.Control.Place;
                TestApp.Input.Click(new Point(place.X + place.Width / 2, place.Bottom - 20), SDLButton.SDL_BUTTON_RIGHT);
                RunFrames();
            }

            TestApp.Click("Create folder");
            TestApp.RunUntil(() => Content.TopDialog != null);
            RunFrames();
            TestApp.Input.TypeText(name);
            PressKey(SDL_Keycode.SDLK_RETURN);
            TestApp.RunUntil(() => App.ActiveTab.Jobs.IsIdle || Content.TopDialog is MessageDialog);
            RunFrames();
        }

        [Test]
        public async Task EditorTakesThePlaceOfThePackageAndItsFiles()
        {
            OpenPackage();
            DoubleClick("a.txt");
            WaitForLoad("a.txt");
            PressCtrl(SDL_Keycode.SDLK_2);
            EditPackage();
            TestApp.RunUntil(() => App.ActiveTab.IsEditor);
            WaitForLoad("Editing test.vpk");
            await Check("[Editing test.vpk]: Folders");

            CreateFolder("one/two");
            CreateFolder("one");
            await Assert.That(GetRows("Folders", Role.Tree)).EndsWith("/test.vpk >one >>two >a.txt >b.txt");
            await Assert.That(GetRows("Files", Role.ListBox)).IsEqualTo("one a.txt b.txt");

            // The menu key keeps selected rows beside a focused one that isn't
            TestApp.Run(() => Content.Act(TestApp.FindEntry("Files", Role.ListBox), ControlAction.Focus));
            PressCtrl(SDL_Keycode.SDLK_A);
            PressCtrl(SDL_Keycode.SDLK_SPACE);
            PressKey(SDL_Keycode.SDLK_APPLICATION);
            await Assert.That(TestApp.FindEntry("Files", Role.ListBox).GetRows(0, 3).Count(static row => row.IsSelected)).IsEqualTo(2);

            CreateFolder("..");
            await Assert.That(Content.TopDialog).IsTypeOf<MessageDialog>();
            PressKey(SDL_Keycode.SDLK_ESCAPE);

            var view = App.ActiveTab.View;
            PressKey(SDL_Keycode.SDLK_F5);
            await Assert.That(App.ActiveTab.View).IsEqualTo(view);

            // Another tab of the package finds the editor
            OpenPackage();
            await Assert.That(TestApp.Titles).IsEqualTo("Editing test.vpk [test.vpk]");
            EditPackage();
            await Assert.That(TestApp.Titles).IsEqualTo("[Editing test.vpk] test.vpk");

            Close("test.vpk");
            Close("Editing test.vpk");
            await CheckClosed();
        }

        [Test]
        public async Task NewPackageGetsFoldersWithoutAnyRows()
        {
            TestApp.Post(() => PackageEditor.OpenNew(App));
            RunFrames();
            WaitForLoad("New VPK");
            CreateFolder(@"\One//two/", opensByKey: true);

            await Assert.That(GetRows("Folders", Role.Tree)).IsEqualTo("new.vpk >one >>two");
            await Assert.That(GetRows("Files", Role.ListBox)).IsEqualTo("one");
        }

        /// <summary>Writes a folder with two files and a hidden one.</summary>
        private string WriteFolder()
        {
            var folder = Path.Combine(Folder, "More");
            Directory.CreateDirectory(Path.Combine(folder, "sub"));
            Directory.CreateDirectory(Path.Combine(folder, ".git"));
            File.WriteAllText(Path.Combine(folder, "One.txt"), "one");
            File.WriteAllText(Path.Combine(folder, "sub", "two.txt"), "two");
            File.WriteAllText(Path.Combine(folder, ".git", "config"), "hidden");
            return folder;
        }

        /// <summary>Chooses an item in the menu of the package, and then paths in the dialog.</summary>
        private void AddFromDisk(string item, params string[] paths)
        {
            Platform.ChooseFiles = () => Task.FromResult<IReadOnlyList<string>>(paths);
            TestApp.Run(() => Content.Act(TestApp.FindEntry("Folders", Role.Tree), ControlAction.Menu, row: 0));
            RunFrames();
            TestApp.Click(item);
            WaitForAnswer();
        }

        private void WaitForAnswer()
        {
            TestApp.RunUntil(() => App.ActiveTab.Jobs.IsIdle || Content.TopDialog != null);
            RunFrames();
        }

        [Test]
        public async Task EditorAddsFoldersAndFiles()
        {
            OpenPackage();
            EditPackage();
            WaitForLoad("Editing test.vpk");
            AddFromDisk("Add existing folder", WriteFolder());
            await Assert.That(GetRows("Folders", Role.Tree)).EndsWith("/test.vpk >more >a.txt >b.txt");
            await Assert.That(GetRows("Files", Role.ListBox)).IsEqualTo("more a.txt b.txt");
            await Check("[Editing test.vpk*]: Folders");
            await Assert.That(Platform.WindowTitle).EndsWith("test.vpk");

            PressCtrl(SDL_Keycode.SDLK_F);
            TestApp.Input.TypeText("txt");
            PressKey(SDL_Keycode.SDLK_RETURN);
            WaitForAnswer();
            await Assert.That(GetRows("Files", Role.ListBox)).IsEqualTo("a.txt b.txt one.txt two.txt");

            // Enter skips the file that exists, and the results don't get the new one
            var file = Path.Combine(Folder, "A.txt");
            var other = Path.Combine(Folder, "c.txt");
            await File.WriteAllTextAsync(file, "New text");
            await File.WriteAllTextAsync(other, "Text c");
            AddFromDisk("Add existing files", file, other);
            PressKey(SDL_Keycode.SDLK_RETURN);
            WaitForAnswer();
            await Assert.That(GetRows("Folders", Role.Tree)).EndsWith(">more >a.txt >b.txt >c.txt");
            await Assert.That(GetRows("Files", Role.ListBox)).IsEqualTo("a.txt b.txt one.txt two.txt");

            AddFromDisk("Add existing files", file);
            PressKey(SDL_Keycode.SDLK_ESCAPE);
            WaitForAnswer();
            await Assert.That(GetRows("Files", Role.ListBox)).IsEqualTo("a.txt b.txt one.txt two.txt");

            AddFromDisk("Add existing files", file);
            TestApp.Click("Replace");
            WaitForAnswer();
            await Assert.That(GetRows("Files", Role.ListBox)).IsEqualTo("b.txt one.txt two.txt");
            await Check("[Editing test.vpk*]: Search text");

            DoubleClick("a.txt");
            WaitForLoad("a.txt");
            PressCtrl(SDL_Keycode.SDLK_A);
            PressCtrl(SDL_Keycode.SDLK_C);
            await Assert.That(Platform.CopiedText).IsEqualTo("New text");
            Close("a.txt");
            Close("Editing test.vpk*");
            await CheckClosed();
        }

        /// <summary>Chooses an item in the menu of a row in the tree.</summary>
        private void Choose(string rowText, string item)
        {
            var tree = TestApp.FindEntry("Folders", Role.Tree);
            var row = tree.GetRows(0, int.MaxValue).First(row => row.Text == rowText).Index;
            TestApp.Run(() => Content.Act(tree, ControlAction.Menu, row: row));
            RunFrames();
            TestApp.Click(item);
            WaitForAnswer();
        }

        private void Rename(string rowText, string name)
        {
            Choose(rowText, "Rename");
            TestApp.Input.TypeText(name);
            PressKey(SDL_Keycode.SDLK_RETURN);
            WaitForAnswer();
        }

        [Test]
        public async Task EditorRenamesAndRemoves()
        {
            OpenPackage();
            EditPackage();
            WaitForLoad("Editing test.vpk");

            Rename("a.txt", "b.txt");
            await Assert.That(Content.TopDialog!.Title).IsEqualTo("Failed to rename");
            PressKey(SDL_Keycode.SDLK_ESCAPE);
            Rename("a.txt", "A.TXT");
            await Check("[Editing test.vpk]: Folders");
            Rename("a.txt", "Z");
            await Assert.That(GetRows("Folders", Role.Tree)).EndsWith("/test.vpk >b.txt >z");
            await Check("[Editing test.vpk*]: Folders");

            // The list stays in the folder while the one around gets another name
            AddFromDisk("Add existing folder", WriteFolder());
            TestApp.Run(() => Content.Act(TestApp.FindEntry("Files", Role.ListBox), ControlAction.Open, row: 0));
            WaitForAnswer();
            TestApp.Run(() => Content.Act(TestApp.FindEntry("Files", Role.ListBox), ControlAction.Open, row: 1));
            WaitForAnswer();
            Rename("more", "less");
            await Assert.That(TestApp.FindEntry("Path", Role.TextField).Value).IsEqualTo("less/sub/");
            await Assert.That(GetRows("Files", Role.ListBox)).IsEqualTo(".. less two.txt");
            await Assert.That(GetRows("Folders", Role.Tree)).EndsWith(">less >>sub >>>two.txt >>one.txt >b.txt >z");

            // Only the second answer merges the folders
            CreateFolder("new");
            CreateFolder("old");
            Rename("old", "new");
            await Assert.That(Content.TopDialog!.Title).IsEqualTo("Rename folder");
            PressKey(SDL_Keycode.SDLK_ESCAPE);
            await Assert.That(GetRows("Files", Role.ListBox)).IsEqualTo(".. less new old two.txt");
            Rename("old", "new");
            PressKey(SDL_Keycode.SDLK_RETURN);
            WaitForAnswer();
            await Assert.That(GetRows("Files", Role.ListBox)).IsEqualTo(".. less new two.txt");

            // Search results keep a file whose new name no longer matches
            PressCtrl(SDL_Keycode.SDLK_F);
            TestApp.Input.TypeText("txt");
            PressKey(SDL_Keycode.SDLK_RETURN);
            WaitForAnswer();
            Rename("one.txt", "c.data");
            await Assert.That(GetRows("Files", Role.ListBox)).IsEqualTo("b.txt c.data two.txt");
            Choose("less", "Remove this folder");
            await Assert.That(GetRows("Files", Role.ListBox)).IsEqualTo("b.txt");
            await Assert.That(TestApp.FindEntry("Path", Role.TextField).Value).IsEmpty();
            PressKey(SDL_Keycode.SDLK_LEFT, SDL_Keymod.SDL_KMOD_LALT);
            WaitForAnswer();
            await Assert.That(GetRows("Files", Role.ListBox)).IsEqualTo("b.txt z");
            Close("Editing test.vpk*");
            await CheckClosed();
        }

        [Test]
        public async Task NewPackageOfAFolder()
        {
            var folder = WriteFolder();
            Platform.ChooseFiles = () => Task.FromResult<IReadOnlyList<string>>([folder]);
            TestApp.Click("File");
            TestApp.Click("Create VPK from folder");
            TestApp.RunUntil(() => TestApp.Titles == "[New VPK*]" && App.ActiveTab.Jobs.IsIdle);
            RunFrames();

            await Assert.That(GetRows("Folders", Role.Tree)).IsEqualTo("More.vpk >sub >one.txt");
            await Assert.That(GetRows("Files", Role.ListBox)).IsEqualTo("sub one.txt");
            await Assert.That(Platform.WindowTitle).EndsWith(folder);

            // An empty folder has no files to add
            AddFromDisk("Add existing folder", Directory.CreateDirectory(Path.Combine(Folder, "empty")).FullName);
            await Assert.That(Content.TopDialog!.Title).IsEqualTo("No files added");
        }

        [Test]
        public async Task ClosingInTheMiddleOfLoads()
        {
            // The package closes before its file has loaded
            var a = Hold("a.txt");
            OpenPackage();
            OpenWithKeys("a.txt");
            Close("test.vpk");
            await Check("[a.txt]: ");
            a.SetResult();
            WaitForLoad("a.txt");
            await Check("[a.txt]: Text");
            Close("a.txt");
            await CheckClosed();

            // Two files load at once, and the first one closes
            a = Hold("a.txt");
            var b = Hold("b.txt");
            OpenPackage();
            OpenWithKeys("a.txt");
            PressCtrl(SDL_Keycode.SDLK_2);
            OpenWithKeys("b.txt");
            await Check("test.vpk [b.txt] a.txt: ");
            Close("a.txt");
            await Check("test.vpk [b.txt]: ");
            b.SetResult();
            WaitForLoad("b.txt");
            await Check("test.vpk [b.txt]: Text");

            // The app closes while the closed file is still read, and another one loads
            b = Hold("b.txt");
            PressCtrl(SDL_Keycode.SDLK_2);
            OpenWithKeys("b.txt");
            TestApp.Post(App.Closing.RequestClose);
            TestApp.RunUntil(() => App.Closing.IsClosed);
            Task? closing = null;
            TestApp.Post(() => closing = App.Closing.CloseViewsAsync());
            RunFrames();
            a.SetResult();
            RunFrames();
            await Assert.That(closing!.IsCompleted).IsFalse();
            await Assert.That(IsPackageOpen).IsTrue();
            b.SetResult();
            TestApp.RunUntil(() => closing.IsCompleted);
            await CheckClosed();
        }
    }
}
