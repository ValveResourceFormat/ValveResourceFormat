using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.App.PackageBrowser;

namespace Tests.Viewer
{
    /// <summary>Tests of adding files on disk to a package and to its folders.</summary>
    public sealed class FileAdditionTest : IDisposable
    {
        private readonly string FolderOnDisk = Directory.CreateTempSubdirectory().FullName;
        private readonly EditedPackage Package = new();
        private readonly PackageFolder Root = new("test.vpk", null);

        public void Dispose()
        {
            Package.Dispose();
            Directory.Delete(FolderOnDisk, recursive: true);
        }

        private string WriteFile(string name, string content)
        {
            var path = Path.Combine(FolderOnDisk, name);
            File.WriteAllText(path, content);
            return path;
        }

        private FileAddition Check(string folderPath, params (string PathOnDisk, string EntryPath)[] files)
        {
            var addition = new FileAddition(Package, Root);
            addition.SetFiles([.. files], folderPath);
            return addition;
        }

        private FileAddition Add(bool replaces, string folderPath, params (string PathOnDisk, string EntryPath)[] files)
        {
            var addition = Check(folderPath, files);
            addition.Add(replaces, new WorkProgress("Title"), CancellationToken.None);
            return addition;
        }

        /// <summary>Paths, contents and size of all files in the folders, and the number of other files in the package.</summary>
        private string Describe()
        {
            var files = Root.EnumerateFiles().ToArray();
            var inPackage = Package.ListFiles().ToHashSet();
            var texts = files.Select(file =>
            {
                Package.ReadEntry(file, out var content);
                var mark = inPackage.Remove(file) ? string.Empty : "!";
                return $"{mark}{file.GetFullPath()}={Encoding.UTF8.GetString(content)}";
            });

            return $"{string.Join(' ', texts)} {Root.TotalSize} {inPackage.Count}";
        }

        [Test]
        [Arguments(false)]
        [Arguments(true)]
        public async Task ReplacesOrSkipsFiles(bool hasChunkFiles)
        {
            var one = WriteFile("one.txt", "1");
            var two = WriteFile("two.txt", "22");

            if (hasChunkFiles)
            {
                Package.SetFileName(Path.Combine(FolderOnDisk, "test_dir.vpk"));
                Package.AddFile("x.txt", "x"u8.ToArray(), multiChunk: true);
            }

            var notInFolders = hasChunkFiles ? 1 : 0;

            var addition = Add(replaces: true, "Sub", (one, "A/One.TXT"), (two, "two.txt"));
            await Assert.That(addition.AddedFiles).Count().IsEqualTo(2);
            await Assert.That(Describe()).IsEqualTo($"sub/a/one.txt=1 sub/two.txt=22 3 {notInFolders}");

            addition = Add(replaces: false, string.Empty, (two, "sub/a/one.txt"), (one, "new.txt"));
            await Assert.That(string.Join('\n', addition.ExistingFiles)).IsEqualTo("sub/a/one.txt");
            await Assert.That(addition.AddedFiles).Count().IsEqualTo(1);
            await Assert.That(addition.ReplacedFiles).IsEmpty();
            await Assert.That(Describe()).IsEqualTo($"sub/a/one.txt=1 sub/two.txt=22 new.txt=1 4 {notInFolders}");

            addition = Add(replaces: true, "sub/a", (two, "one.txt"));
            await Assert.That(addition.HasOnlyExistingFiles).IsTrue();
            await Assert.That(addition.ReplacedFiles).Count().IsEqualTo(1);
            await Assert.That(Describe()).IsEqualTo($"sub/a/one.txt=22 sub/two.txt=22 new.txt=1 5 {notInFolders}");
        }

        [Test]
        public async Task FileThatCannotBeReadLeavesTheOldOne()
        {
            var one = WriteFile("one.txt", "1");
            Add(replaces: true, string.Empty, (one, "a.txt"));

            // A folder can't be opened as a file on any system
            var addition = Add(replaces: true, string.Empty, (FolderOnDisk, "a.txt"), (one, "b.txt"));
            await Assert.That(addition.FailedFiles).Count().IsEqualTo(1);
            await Assert.That(Describe()).IsEqualTo("a.txt=1 b.txt=1 2 0");
        }

        [Test]
        public async Task InvalidAndRepeatedPathsAreListed()
        {
            var addition = Check("sub", ("1", ".gitignore"), ("2", "a/Same.txt"), ("3", "a/same.TXT"), ("4", "good.txt"));
            await Assert.That(addition.InvalidFiles).Count().IsEqualTo(2);
            await Assert.That(addition.InvalidFiles[0]).StartsWith("1:");
            await Assert.That(addition.InvalidFiles[1]).StartsWith("3:");
        }

        [Test]
        public async Task TooLargeFilesNameTheAnswerThatWouldFit()
        {
            var small = WriteFile("small", "1");
            var large = WriteFile("large", string.Empty);

            using (var stream = new FileStream(large, FileMode.Open))
            {
                // Takes no time, because nothing is written
                stream.SetLength(1L << 31);
            }

            Add(replaces: true, string.Empty, (small, "a"));

            var addition = Check(string.Empty, (large, "a"), (small, "b"));
            await Assert.That(addition.GetSizeError(replaces: false)).IsNull();
            await Assert.That(addition.GetSizeError(replaces: true)).EndsWith("Skipping the existing files would fit.");

            addition = Check(string.Empty, (large, "b"));
            await Assert.That(addition.GetSizeError(replaces: true)).DoesNotContain("would fit");
        }
    }
}
