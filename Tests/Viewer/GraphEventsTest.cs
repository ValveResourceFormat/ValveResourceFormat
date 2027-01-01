using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using ValveResourceFormat.Animation;
using ValveResourceFormat.App.Viewers;

namespace Tests.Viewer
{
    /// <summary>Tests of the lines about the last events of an animation graph.</summary>
    public class GraphEventsTest
    {
        /// <summary>Texts of the lines, with brackets around soft ones.</summary>
        private static string Describe(GraphEvents events)
            => string.Join('|', events.Lines.Select(static line => line.IsSoft ? $"[{line.Text}]" : line.Text));

        /// <summary>Updates the lines with an update of the graph that samples events with these names.</summary>
        private static void Update(GraphEvents events, double seconds, params string[] names)
        {
            var sampled = new SampledEventsBuffer();

            foreach (var name in names)
            {
                sampled.EmplaceGraphEvent(0, GraphEventType.Timed, name, isFromActiveBranch: true);
            }

            events.Update(sampled, (long)(seconds * Stopwatch.Frequency));
        }

        [Test]
        public async Task EventGoesDarkAndLeavesLater()
        {
            var events = new GraphEvents();
            await Assert.That(Describe(events)).IsEqualTo("[No events]");

            // The same event from two branches is one line
            Update(events, 1, "a", "b", "a");
            await Assert.That(Describe(events)).IsEqualTo("a|b");
            await Assert.That(events.Lines[0].EndText).IsEqualTo("Timed");

            Update(events, 1.1, "b", "c");
            await Assert.That(Describe(events)).IsEqualTo("[a]|b|c");

            var lines = events.Lines;
            Update(events, 1.2, "b", "c");
            await Assert.That(events.Lines).IsSameReferenceAs(lines);

            // An event that comes back lights up in its place
            Update(events, 2.4, "a");
            await Assert.That(Describe(events)).IsEqualTo("a|[b]|[c]");

            Update(events, 2.8, "a");
            await Assert.That(Describe(events)).IsEqualTo("a");

            Update(events, 4.4);
            await Assert.That(Describe(events)).IsEqualTo("[No events]");
        }

        [Test]
        public async Task LastLineCountsTheRest()
        {
            var events = new GraphEvents();
            Update(events, 1, "a", "b", "c", "d", "e", "f", "g", "h");
            await Assert.That(Describe(events)).IsEqualTo("a|b|c|d|e|f|g|h");

            Update(events, 1.1, "i");
            await Assert.That(Describe(events)).IsEqualTo("[a]|[b]|[c]|[d]|[e]|[f]|[g]|[+2 more]");
        }
    }
}
