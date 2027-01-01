using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using ValveResourceFormat.App.Configuration;

namespace Tests.Viewer
{
    /// <summary>Tests of replacing an executable, with small text files.</summary>
    public sealed class ExecutableSwapTest : IDisposable
    {
        private static readonly string NewHash = Convert.ToHexStringLower(SHA256.HashData(Encoding.ASCII.GetBytes("new build")));

        private readonly string Folder = Directory.CreateTempSubdirectory(nameof(ExecutableSwapTest)).FullName;

        private string Executable => Path.Combine(Folder, "app.exe");

        private string Download => Path.Combine(Folder, "download");

        public ExecutableSwapTest()
        {
            Write(Executable, "old build");
            Write(Download, "new build");
        }

        private static void Write(string path, string text) => File.WriteAllText(path, text);

        private static string Read(string path) => File.ReadAllText(path);

        public void Dispose() => Directory.Delete(Folder, recursive: true);

        /// <summary>Swaps the files, while renaming fails as often as the test asks.</summary>
        /// <param name="failures">Number of failed renames to the name of the executable.</param>
        /// <param name="failsRestore">Whether the old executable can't get back either.</param>
        private void Swap(int failures = 0, bool failsRestore = false)
        {
            ExecutableSwap.Swap(Executable, Download, NewHash, (from, to) =>
            {
                var isRestore = from.EndsWith(".old", StringComparison.Ordinal);

                if (isRestore && failsRestore)
                {
                    throw new IOException("Still in use");
                }

                if (from.EndsWith(".new", StringComparison.Ordinal) && failures-- > 0)
                {
                    throw new UnauthorizedAccessException("In use");
                }

                File.Move(from, to);
            }, TimeSpan.Zero);
        }

        [Test]
        [Arguments(0)]
        [Arguments(4)]
        public async Task OldExecutableStaysBesideTheNewOne(int failures)
        {
            Write(Executable + ".old", "older build");
            Write(Executable + ".new", "part of a build that was never put in place");
            Swap(failures);

            await Assert.That(Read(Executable)).IsEqualTo("new build");
            await Assert.That(Read(Executable + ".old")).IsEqualTo("old build");
            await Assert.That(File.Exists(Executable + ".new")).IsFalse();
        }

        [Test]
        [Arguments("last update in use")]
        [Arguments("no space")]
        [Arguments("wrong hash")]
        [Arguments("new file in use")]
        public async Task ErrorLeavesTheOldExecutable(string error)
        {
            var failures = 0;

            switch (error)
            {
                // Nothing can delete or write a file where a folder is
                case "last update in use":
                    Directory.CreateDirectory(Executable + ".old");
                    break;
                case "no space":
                    Directory.CreateDirectory(Executable + ".new");
                    break;
                case "wrong hash":
                    Write(Download, "another file");
                    break;
                case "new file in use":
                    failures = 5;
                    break;
            }

            await Assert.That(() => Swap(failures)).Throws<Exception>();
            await Assert.That(Read(Executable)).IsEqualTo("old build");
            await Assert.That(File.Exists(Executable + ".new")).IsFalse();
        }

        [Test]
        public async Task FailedFirstCopyStays()
        {
            File.Delete(Executable);

            await Assert.That(() => Swap(failures: 5)).Throws<UnauthorizedAccessException>();
            await Assert.That(Read(Executable + ".new")).IsEqualTo("new build");
        }

        [Test]
        public async Task NewBuildStaysWhenTheOldOneCannotGetBack()
        {
            var error = await Assert.That(() => Swap(failures: 1, failsRestore: true)).Throws<IOException>();

            await Assert.That(error!.Message).Contains($"rename {Executable}.new to app.exe");
            await Assert.That(Read(Executable + ".new")).IsEqualTo("new build");
            await Assert.That(Read(Executable + ".old")).IsEqualTo("old build");
        }
    }
}
