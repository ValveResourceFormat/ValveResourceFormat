using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using ValveResourceFormat.App.Configuration;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.App.Platform;
using ValveResourceFormat.UI.Base;

namespace Tests.Viewer
{
    /// <summary>Tests of what follows a choice in the native dialog to save a file.</summary>
    [NotInParallel(nameof(Settings))]
    public sealed class SaveFileTest : IDisposable
    {
        private static readonly FileType[] Types =
        [
            new("vmdl file", "vmdl"),
            new("glTF Binary", "glb"),
            new("Two extensions", "jpg;jpeg"),
            new("All files", FileType.AllFiles),
        ];

        private readonly string Folder = Directory.CreateTempSubdirectory(nameof(SaveFileTest)).FullName;
        private readonly TestPlatform Platform = new();
        private readonly TestApp TestApp;

        public SaveFileTest() => TestApp = new TestApp(Platform, new Size(765, 464));

        public void Dispose()
        {
            Settings.Change(static _ => new AppConfig());
            TestApp.Dispose();
            Directory.Delete(Folder, recursive: true);
        }

        [Test]
        [Arguments("chicken.vmdl", 0, "chicken.vmdl")]
        [Arguments("chicken.vmdl", 1, "chicken.glb")]
        [Arguments("mychicken.VMDL", 1, "mychicken.glb")]
        [Arguments("a.txt", 0, "a.txt.vmdl")]
        [Arguments("a.glb", 0, "a.glb")]
        [Arguments("a.GLB", 1, "a.GLB")]
        [Arguments("a", 1, "a.glb")]
        [Arguments("ghost_anim.001", 0, "ghost_anim.001.vmdl")]
        [Arguments("a.jpeg", 2, "a.jpeg")]
        [Arguments("a", 2, "a.jpg")]
        [Arguments("a.txt", 3, "a.txt")]
        [Arguments("a.glb", null, "a.glb")]
        [Arguments("a.txt", null, "a.txt.vmdl")]
        public async Task NameEndsInTheExtensionOfTheType(string name, int? type, string expected)
        {
            var file = AppFileDialogs.CompleteName(new ChosenFile(@"C:\folder.vmdl\" + name, type), "chicken.vmdl", Types);

            await Assert.That(file.Path).IsEqualTo(@"C:\folder.vmdl\" + expected);
        }

        [Test]
        [Arguments("chicken.vmdl", 1, "glb")]
        [Arguments("a.glb", 0, "glb")]
        [Arguments("a.glb", null, "glb")]
        [Arguments("a.txt", 0, "vmdl")]
        public async Task TypedExtensionCountsBeforeTheChosenType(string name, int? type, string expected)
        {
            var file = AppFileDialogs.CompleteName(new ChosenFile(name, type), "chicken.vmdl", Types);

            await Assert.That(file.Type.Extensions).IsEqualTo(expected);
        }

        [Test]
        [Arguments("a.glb", 1, "", true)]
        [Arguments("a.vmdl", 1, "Replace", true)]
        [Arguments("a.vmdl", 1, "Cancel", false)]
        public async Task AsksOnlyAboutANameThatTheDialogDidNotSee(string name, int type, string answer, bool isSaved)
        {
            await File.WriteAllTextAsync(Path.Combine(Folder, "a.glb"), "");
            Platform.SavedFile = new ChosenFile(Path.Combine(Folder, name), type);

            FileToSave? file = null;
            var saving = Task.CompletedTask;
            TestApp.Post(() => saving = TestApp.App.Jobs.Start("Save", async job => file = await AppFileDialogs.SaveFile(TestApp.App, job, "Title", "a.vmdl", Types)).Ended);
            TestApp.RunFrame();

            if (answer.Length > 0)
            {
                TestApp.RunUntil(() => TestApp.Content.TopDialog != null);
                TestApp.RunFrame();
                TestApp.Input.Click(TestApp.Find(answer));
                TestApp.RunFrame();
            }

            TestApp.RunUntil(() => saving.IsCompleted);

            await Assert.That(file != null).IsEqualTo(isSaved);
            await Assert.That(Settings.Config.SaveDirectory).IsEqualTo(isSaved ? Folder : "");
        }

        [Test]
        public async Task NextDialogWaitsUntilTheOpenOneCloses()
        {
            var answer = new TaskCompletionSource<IReadOnlyList<string>>(TaskCreationOptions.RunContinuationsAsynchronously);
            var jobs = new List<Job>();
            Platform.ChooseFiles = () => answer.Task;

            TestApp.Post(() =>
            {
                for (var i = 0; i < 3; i++)
                {
                    jobs.Add(TestApp.App.Jobs.Start("Open", job => AppFileDialogs.OpenFiles(TestApp.App, job, title: null, Types)));
                }
            });
            TestApp.RunFrames();
            var countAtOnce = Platform.FileDialogCount;

            // A cancelled wait takes no turn
            TestApp.Post(jobs[1].Cancel);
            TestApp.RunUntil(() => jobs[1].Ended.IsCompleted);
            var isBlocked = TestApp.Content.HasNativeDialog;

            answer.SetResult([]);
            TestApp.RunUntil(() => jobs.TrueForAll(static job => job.Ended.IsCompleted));

            await Assert.That(countAtOnce).IsEqualTo(1);
            await Assert.That(isBlocked).IsTrue();
            await Assert.That(Platform.FileDialogCount).IsEqualTo(2);
            await Assert.That(TestApp.Content.HasNativeDialog).IsFalse();
        }
    }
}
