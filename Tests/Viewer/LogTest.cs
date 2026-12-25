using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Source2Viewer.UI.Base;

namespace Tests.Viewer
{
    public class LogTest
    {
        // The lines of this test would push those of the other tests with this key out of what get_log gives
        [Test]
        [NotInParallel(nameof(Log))]
        public async Task KeepsEveryLineOfManyThreads()
        {
            const int ThreadCount = 8;
            const int LineCount = 3000;

            var first = Log.ReadFrom(0).Length;
            var threads = new List<Thread>();

            for (var i = 0; i < ThreadCount; i++)
            {
                var component = $"{nameof(KeepsEveryLineOfManyThreads)}{i}";
                threads.Add(new Thread(() =>
                {
                    for (var line = 0; line < LineCount; line++)
                    {
                        Log.Info(component, $"line {line}");
                    }
                }));
            }

            threads.ForEach(thread => thread.Start());
            threads.ForEach(thread => thread.Join());

            var lines = Log.ReadFrom(first);

            // Other tests may log at the same time
            await Assert.That(lines.Select(line => line.Number).SequenceEqual(Enumerable.Range(first, lines.Length))).IsTrue();

            for (var i = 0; i < ThreadCount; i++)
            {
                var component = $"{nameof(KeepsEveryLineOfManyThreads)}{i}";
                var messages = lines.Where(line => line.Component == component).Select(line => line.Message);
                await Assert.That(messages.SequenceEqual(Enumerable.Range(0, LineCount).Select(line => $"line {line}"))).IsTrue();
            }

            var middle = first + lines.Length / 2;
            var rest = Log.ReadFrom(middle);
            await Assert.That(rest[0]).IsEqualTo(lines[middle - first]);
        }

        [Test]
        public async Task KeepsWhatWasLogged()
        {
            const string Component = nameof(KeepsWhatWasLogged);

            var first = Log.ReadFrom(0).Length;
            var before = DateTime.Now;

            Log.Debug(Component, "a debug line");
            Log.Info(Component, "an information line");
            Log.Warn(Component, "a warning");
            Log.Error(Component, "an error\nwith a second line");

            var after = DateTime.Now;
            var lines = Log.ReadFrom(first).Where(line => line.Component == Component).ToList();
            var texts = lines.Select(line => $"{line.Category}: {line.Message}");

            await Assert.That(string.Join('|', texts)).IsEqualTo("DEBUG: a debug line|INFO: an information line|WARN: a warning|ERROR: an error\nwith a second line");
            await Assert.That(lines.All(line => line.Time >= before && line.Time <= after)).IsTrue();
        }
    }
}
