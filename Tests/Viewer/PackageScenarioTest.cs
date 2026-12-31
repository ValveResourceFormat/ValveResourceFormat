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
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.FileTypes;
using ValveResourceFormat.App.Main;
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
            TestApp.RunUntil(() => Tabs.Tabs.Single(tab => tab.Title == title) is not { View: null, Error: null });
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
            PressCtrl(SDL_Keycode.SDLK_1);
            await Check("[test.vpk] b.txt: Folders");
            OpenWithKeys("a.txt");
            await Check("test.vpk [a.txt] b.txt: ");
            await Assert.That(Content.Describe().Exists(static entry => entry.Role == Role.ProgressBar)).IsTrue();
            RepeatedFrame.AllocatesNothing(() => Content.Build(new Size(500, 400), 1, Time += TimeSpan.FromMilliseconds(16)));

            // The cancelled load still reads the package afterwards
            var context = App.ActiveTab!.Context!;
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
            await Assert.That(Shown).IsEqualTo(": ");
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
            PressCtrl(SDL_Keycode.SDLK_1);
            OpenWithKeys("b.txt");
            await Check("test.vpk [b.txt] a.txt: ");
            Close("a.txt");
            await Check("test.vpk [b.txt]: ");
            b.SetResult();
            WaitForLoad("b.txt");
            await Check("test.vpk [b.txt]: Text");

            // The app closes while the closed file is still read, and another one loads
            b = Hold("b.txt");
            PressCtrl(SDL_Keycode.SDLK_1);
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
