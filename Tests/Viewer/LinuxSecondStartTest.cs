using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using TUnit.Core.Enums;
using ValveResourceFormat.App.Platform;

namespace Tests.Viewer
{
    /// <summary>Tests of <see cref="LinuxSecondStart"/>, which also work on Windows. On macOS, closing a Unix socket may not end Accept.</summary>
    [ExcludeOn(OS.MacOS)]
    public sealed class LinuxSecondStartTest : IDisposable
    {
        /// <summary>Time after which an app counts as stuck.</summary>
        private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

        private readonly string Folder = Path.Join(Path.GetTempPath(), Path.GetRandomFileName());

        /// <summary>Name of each app that took files, followed by the files.</summary>
        private readonly BlockingCollection<string> Taken = [];

        public void Dispose()
        {
            Directory.Delete(Folder, recursive: true);
            Taken.Dispose();
        }

        private FileListener StartApp(string name, Func<bool>? canTake = null) => new(Folder, canTake ?? (static () => true), (_, files) =>
        {
            Taken.Add(name);

            foreach (var file in files)
            {
                Taken.Add(file);
            }
        }, (int)Timeout.TotalMilliseconds);

        /// <summary>Starts an app with files. Waits longer than usual, because other tests keep the processor busy.</summary>
        private bool TryHandOver(params string[] args) => LinuxSecondStart.TryHandOver(Folder, args, (int)Timeout.TotalMilliseconds);

        /// <summary>Waits for the next names and files, because an app opens the files after the answer.</summary>
        private List<string?> Take(int count)
        {
            var items = new List<string?>();

            for (var i = 0; i < count; i++)
            {
                Taken.TryTake(out var item, Timeout);
                items.Add(item);
            }

            return items;
        }

        /// <summary>Makes all sockets so far older than the next one.</summary>
        private void PassTime()
        {
            foreach (var file in Directory.GetFiles(Folder))
            {
                File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddHours(-1));
            }
        }

        [Test]
        public async Task FilesGoToTheAppThatStartedLast()
        {
            const string Name = "a b, #1 100%20 日本.vpk";

            using var first = StartApp("first");
            PassTime();
            using var second = StartApp("second");

            await Assert.That(TryHandOver(Name, "vpk:C:/a.vpk:b.txt")).IsTrue();
            await Assert.That(Take(3).SequenceEqual(["second", Path.GetFullPath(Name), "vpk:C:/a.vpk:b.txt"])).IsTrue();

            second.Dispose();
            await Assert.That(TryHandOver(Name)).IsTrue();
            await Assert.That(Take(2).SequenceEqual(["first", Path.GetFullPath(Name)])).IsTrue();

            first.Dispose();
            await Assert.That(TryHandOver(Name)).IsFalse();
        }

        [Test]
        public async Task SocketOfACrashedAppIsDeleted()
        {
            using var app = StartApp("app");
            PassTime();

            // Nobody listens there, as after a crash
            var path = Path.Join(Folder, FileListener.NamePattern.Replace("*", "stale", StringComparison.Ordinal));
            using var stale = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            stale.Bind(new UnixDomainSocketEndPoint(path));

            await Assert.That(TryHandOver("vpk:a")).IsTrue();
            await Assert.That(Take(2).SequenceEqual(["app", "vpk:a"])).IsTrue();
            await Assert.That(File.Exists(path)).IsFalse();
        }

        [Test]
        public async Task AppCanRefuseTheFiles()
        {
            using var app = StartApp("app", static () => false);

            await Assert.That(TryHandOver("vpk:a")).IsFalse();
        }

        [Test]
        public async Task StoppedAppRefusesTheFilesOfAnOpenConnection()
        {
            Action stop = static () => { };
            using var app = StartApp("app", () =>
            {
                stop();
                return true;
            });
            stop = app.Dispose;

            await Assert.That(LinuxSecondStart.TryHandOver(Folder, ["vpk:a"])).IsFalse();
            await Assert.That(Taken).IsEmpty();
        }

        // Windows accepts an answer that nobody reads
        [Test]
        [RunOn(OS.Linux)]
        public async Task AppDoesNotOpenTheFilesOfAStartThatHasGivenUp()
        {
            using var asked = new ManualResetEventSlim();
            using var gone = new ManualResetEventSlim();
            using var app = StartApp("app", () =>
            {
                asked.Set();
                gone.Wait(Timeout);
                return true;
            });

            using (var impatient = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified))
            {
                await impatient.ConnectAsync(new UnixDomainSocketEndPoint(Directory.GetFiles(Folder).Single()));
                impatient.Send(Encoding.UTF8.GetBytes("\0vpk:late"));
                impatient.Shutdown(SocketShutdown.Send);
                asked.Wait(Timeout);
            }

            gone.Set();

            await Assert.That(TryHandOver("vpk:a")).IsTrue();
            await Assert.That(Take(2).SequenceEqual(["app", "vpk:a"])).IsTrue();
        }
    }
}
