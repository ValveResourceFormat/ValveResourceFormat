using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ValveResourceFormat.UI.Base;

namespace Tests.Viewer
{
    public class LogTest
    {
        // So many lines would push the lines of other tests with this key out of get_log
        [Test]
        [NotInParallel(nameof(Log))]
        public async Task KeepsEveryLineOfManyThreads()
        {
            const int ThreadCount = 8;
            const int LineCount = 3000;

            var first = Log.Count;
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
    }
}
