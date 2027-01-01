using System.Linq;
using System.Threading.Tasks;
using ValvePak;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.PackageBrowser;

namespace Tests.Viewer
{
    /// <summary>Tests of a new name for a folder, in the package and in its folders.</summary>
    public sealed class FolderRenameTest : IDisposable
    {
        private readonly EditedPackage EditedPackage = new();
        private readonly PackageFolder Root = new("test.vpk", null);

        public void Dispose() => EditedPackage.Dispose();

        /// <summary>Creates files with one byte each, and folders without files for paths with a slash at the end. Keeps capital letters.</summary>
        private void Create(string paths)
        {
            foreach (var path in paths.Split(','))
            {
                if (path[^1] == '/')
                {
                    Root.CreateFolder(path[..^1]);
                    continue;
                }

                var nameStart = path.LastIndexOf('/', StringComparison.Ordinal) + 1;
                var file = EditedPackage.AddFile(path, [1]);
                file.FileName = path[nameStart..^4];
                file.DirectoryName = nameStart == 0 ? " " : path[..(nameStart - 1)];
                Root.AddFile(file);
            }

            Root.Sort();
        }

        /// <summary>Lists all files, and the folders without any. Throws when a file is not where its path says, or a size is wrong.</summary>
        private static List<string> ListFiles(PackageFolder folder)
        {
            var lines = new List<string>();

            foreach (var item in folder.SortedItems)
            {
                if (item.File != null)
                {
                    lines.Add(item.GetPath());

                    if (item.File.GetDirectoryPath() != folder.GetPath())
                    {
                        throw new InvalidOperationException($"{item.GetPath()} is in {folder.GetPath()}");
                    }
                }
                else
                {
                    lines.AddRange(ListFiles(item.Folder!));
                }
            }

            if (folder.TotalSize != folder.EnumerateFiles().Count())
            {
                throw new InvalidOperationException($"{folder.GetPath()} has the size {folder.TotalSize}");
            }

            return lines.Count == 0 ? [$"{folder.GetPath()}/"] : lines;
        }

        private string Describe() => string.Join(',', ListFiles(Root));

        [Test]
        [Arguments("a/b/1.txt,a/2.txt,a/c/,x.txt", "a", "New", "new/b/1.txt,new/c/,new/2.txt,x.txt")]
        [Arguments("a/", "a", "b", "b/")]
        [Arguments("Up/,up/1.txt", "Up", "x", "up/1.txt,x/")]
        // Merged, also with subfolders that both have
        [Arguments("a/b/1.txt,a/2.txt,c/b/3.txt,c/b/d/,e.txt", "a", "c", "c/b/d/,c/b/1.txt,c/b/3.txt,c/2.txt,e.txt")]
        // All capital letters inside get lost, which can make one folder of two
        [Arguments("a/B/1.txt,a/b/2.txt,a/B/C/3.txt,a/E/,a/F.txt,a/ /4.txt", "a", "x", "x/ /4.txt,x/b/c/3.txt,x/b/1.txt,x/b/2.txt,x/e/,x/f.txt")]
        public async Task ContentMovesAlong(string paths, string folder, string name, string expected)
        {
            Create(paths);
            var renamed = Root.FindFolder(folder)!;
            var parent = new PackageItem(renamed.Parent!).GetPath();
            var hadTarget = Root.FindFolder($"{parent}{name}") != null;
            var rename = new FolderRename(EditedPackage, Root, renamed, $"{parent}{name}");

            await Assert.That(rename.Apply()).IsNull();
            await Assert.That(Describe()).IsEqualTo(expected);
            await Assert.That(EditedPackage.ListFiles().ToHashSet().SetEquals(Root.EnumerateFiles())).IsTrue();

            // The same object, unless another folder has taken over the content
            await Assert.That(renamed.IsRemoved).IsEqualTo(hadTarget);
            await Assert.That(renamed.FindClosest()).IsEqualTo(hadTarget ? Root : renamed);
        }

        [Test]
        [Arguments("a/b/1.txt,c/b/1.txt")]
        [Arguments("a/1.txt,a/File.txt,a/file.txt")]
        public async Task RefusedNameChangesNothing(string paths)
        {
            Create(paths);
            var before = Describe();
            var rename = new FolderRename(EditedPackage, Root, Root.FindFolder("a")!, "c");

            await Assert.That(rename.Apply()).IsNotNull();
            await Assert.That(Describe()).IsEqualTo(before);
        }
    }
}
